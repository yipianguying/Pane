#pragma once
#include <atomic>
#include <dwmapi.h>
#pragma comment(lib,"dwmapi.lib")

namespace pane_record {
struct Capture {
    HWND window;
    RECT area, monitorBounds{};
    int width, height;
    SizeInt32 poolSize{};
    com_ptr<ID3D11Device> device;
    com_ptr<ID3D11DeviceContext> context;
    com_ptr<ID3D11Texture2D> staging;
    int stagingWidth=0, stagingHeight=0;
    IDirect3DDevice graphics{nullptr};
    GraphicsCaptureItem target{nullptr};
    Direct3D11CaptureFramePool pool{nullptr};
    GraphicsCaptureSession session{nullptr};
    std::shared_ptr<std::atomic_bool> closed=std::make_shared<std::atomic_bool>(false);
    GraphicsCaptureItem::Closed_revoker revoker;
    com_ptr<IWICImagingFactory> wic=create_instance<IWICImagingFactory>(CLSID_WICImagingFactory);
    Capture(HWND hwnd,RECT rect,int w,int h,bool cursor) : window(hwnd),area(rect),width(w),height(h) {
        auto factory=get_activation_factory<GraphicsCaptureItem,IGraphicsCaptureItemInterop>();
        if (hwnd) {
            check_hresult(factory->CreateForWindow(hwnd,guid_of<GraphicsCaptureItem>(),put_abi(target)));
        } else {
            auto monitor=MonitorFromRect(&rect,MONITOR_DEFAULTTONULL);
            MONITORINFO info{sizeof(info)};
            check_bool(monitor && GetMonitorInfoW(monitor,&info));
            monitorBounds=info.rcMonitor;
            RECT overlap;
            if (!IntersectRect(&overlap,&rect,&monitorBounds) || !EqualRect(&overlap,&rect)) throw hresult_invalid_argument();
            check_hresult(factory->CreateForMonitor(monitor,guid_of<GraphicsCaptureItem>(),put_abi(target)));
        }
        check_hresult(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            nullptr,0,D3D11_SDK_VERSION,device.put(),nullptr,context.put()));
        com_ptr<IInspectable> inspectable;
        check_hresult(CreateDirect3D11DeviceFromDXGIDevice(device.as<IDXGIDevice>().get(),inspectable.put()));
        graphics=inspectable.as<IDirect3DDevice>();
        poolSize=target.Size();
        pool=Direct3D11CaptureFramePool::CreateFreeThreaded(graphics,DirectXPixelFormat::B8G8R8A8UIntNormalized,2,poolSize);
        session=pool.CreateCaptureSession(target);
        session.IsCursorCaptureEnabled(cursor);
        // IsBorderRequired 在 IGraphicsCaptureSession3（Windows 11 22000+）。Windows 10 上接口不存在，
        // 调用会抛异常并让整个录屏不可用；Win11 未取得用户授权时同样抛。Win10 系统反正必带系统边框，尽力而为即可。
        try { session.IsBorderRequired(false); } catch (...) {}
        revoker=target.Closed(auto_revoke,[flag=closed](auto&&,auto&&) { flag->store(true); });
        session.StartCapture();
    }
    ~Capture() {
        try { session.Close(); } catch (...) {}
        try { pool.Close(); } catch (...) {}
    }
    HRESULT read(BYTE* dest, RECT* bounds, const RECT* windowCrop=nullptr) {
        if (closed->load() || (window && !IsWindow(window))) return HRESULT_FROM_WIN32(ERROR_INVALID_WINDOW_HANDLE);
        if (window && FAILED(DwmGetWindowAttribute(window,DWMWA_EXTENDED_FRAME_BOUNDS,bounds,sizeof(RECT))))
            check_bool(GetWindowRect(window,bounds));
        if (!window) *bounds=area;
        auto frame=pool.TryGetNextFrame();
        if (!frame) { check_hresult(device->GetDeviceRemovedReason()); return S_FALSE; }
        if (auto newer=pool.TryGetNextFrame()) frame=std::move(newer);
        auto size=frame.ContentSize();
        if (size.Width<=0 || size.Height<=0) return S_FALSE;
        if (size.Width!=poolSize.Width || size.Height!=poolSize.Height) {
            frame.Close();
            pool.Recreate(graphics,DirectXPixelFormat::B8G8R8A8UIntNormalized,2,size);
            poolSize=size;
            return S_FALSE;
        }
        com_ptr<ID3D11Texture2D> source;
        check_hresult(frame.Surface().as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>()
            ->GetInterface(IID_PPV_ARGS(source.put())));
        int x=window?0:area.left-monitorBounds.left, y=window?0:area.top-monitorBounds.top;
        int sw=window?size.Width:area.right-area.left, sh=window?size.Height:area.bottom-area.top;
        if (windowCrop) {
            // 长截图保留原始物理像素。不同窗口的捕获面可能包含或省略不可见的调整大小边框。
            RECT origin=*bounds;
            if (origin.right-origin.left!=size.Width || origin.bottom-origin.top!=size.Height) {
                if (!GetWindowRect(window,&origin) || origin.right-origin.left!=size.Width ||
                    origin.bottom-origin.top!=size.Height) return E_BOUNDS;
            }
            x=windowCrop->left-origin.left; y=windowCrop->top-origin.top;
            sw=width; sh=height;
            if (x<0 || y<0) return E_BOUNDS;
        }
        if (x+sw>size.Width || y+sh>size.Height) return E_BOUNDS;
        if (stagingWidth!=sw || stagingHeight!=sh) {
            staging=nullptr;
            D3D11_TEXTURE2D_DESC d{};
            d.Width=sw; d.Height=sh; d.MipLevels=d.ArraySize=d.SampleDesc.Count=1;
            d.Format=DXGI_FORMAT_B8G8R8A8_UNORM; d.Usage=D3D11_USAGE_STAGING; d.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
            check_hresult(device->CreateTexture2D(&d,nullptr,staging.put()));
            stagingWidth=sw; stagingHeight=sh;
        }
        D3D11_BOX crop{UINT(x),UINT(y),0,UINT(x+sw),UINT(y+sh),1};
        context->CopySubresourceRegion(staging.get(),0,0,0,0,source.get(),0,&crop);
        D3D11_MAPPED_SUBRESOURCE map{};
        check_hresult(context->Map(staging.get(),0,D3D11_MAP_READ,0,&map));
        try {
            if (sw==width && sh==height) {
                for (int row=0;row<sh;++row) memcpy(dest+size_t(row)*width*4,
                    static_cast<const BYTE*>(map.pData)+size_t(row)*map.RowPitch,width*4);
            } else {
                double scale=std::min(double(width)/sw,double(height)/sh);
                int dw=std::clamp(int(std::lround(sw*scale)),1,width),dh=std::clamp(int(std::lround(sh*scale)),1,height);
                com_ptr<IWICBitmap> bitmap;
                check_hresult(wic->CreateBitmapFromMemory(sw,sh,GUID_WICPixelFormat32bppBGR,map.RowPitch,
                    map.RowPitch*sh,static_cast<BYTE*>(map.pData),bitmap.put()));
                com_ptr<IWICBitmapScaler> scaler;
                check_hresult(wic->CreateBitmapScaler(scaler.put()));
                check_hresult(scaler->Initialize(bitmap.get(),dw,dh,WICBitmapInterpolationModeLinear));
                memset(dest,0,size_t(width)*height*4);
                auto offset=((height-dh)/2*width+(width-dw)/2)*4;
                check_hresult(scaler->CopyPixels(nullptr,width*4,(height*width*4)-offset,dest+offset));
            }
        } catch (...) { context->Unmap(staging.get(),0); throw; }
        context->Unmap(staging.get(),0);
        return S_OK;
    }
};
}

RECORD_API HRESULT PaneRecordCaptureOpen(HWND window,RECT rect,int w,int h,int cursor,pane_record::Capture** result) noexcept {
    try { *result=new pane_record::Capture(window,rect,w,h,cursor!=0); return S_OK; } catch (...) { return to_hresult(); }
}
RECORD_API HRESULT PaneRecordRead(pane_record::Capture* capture,BYTE* pixels,RECT* area) noexcept {
    try { return capture->read(pixels,area); } catch (...) { return to_hresult(); }
}
RECORD_API void PaneRecordCaptureClose(pane_record::Capture* capture) noexcept { delete capture; }
