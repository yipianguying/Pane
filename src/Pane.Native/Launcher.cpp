#define NOMINMAX
#include <windows.h>
#include <shlobj.h>
#include <appmodel.h>
#include <dwmapi.h>
#pragma comment(lib,"dwmapi.lib")
#include <shobjidl.h>
#include <propkey.h>
#include <propsys.h>
#include <wincodec.h>
#include <powrprof.h>
#include <wrl/client.h>
#include <filesystem>
#include <vector>
#include <string>
#include <atomic>
#include <optional>
#include "BoundedOpen.h"
#include "LauncherOpenPolicy.h"
using Microsoft::WRL::ComPtr;
#define API extern "C" __declspec(dllexport)
namespace {
// 搜狗 TSF 在 Pane 的 UI 线程创建非置顶候选窗，组词时文本框里只有占位空格。
// 只监听本线程的显示/隐藏事件，不轮询，不激活候选窗，不改变其他进程的窗口。
thread_local HWINEVENTHOOK imeEvents{};
thread_local HWND raisedCandidate{};
constexpr UINT candidateFlags=SWP_NOMOVE|SWP_NOSIZE|SWP_NOACTIVATE|SWP_NOOWNERZORDER;

bool isSogouCandidate(HWND hwnd) {
 wchar_t name[64]{};
 return GetWindowThreadProcessId(hwnd,nullptr)==GetCurrentThreadId() &&
        GetClassNameW(hwnd,name,64) && wcscmp(name,L"SoPY_Comp")==0;
}
void restoreCandidate() {
 HWND hwnd=raisedCandidate;
 raisedCandidate=nullptr;
 if(hwnd && isSogouCandidate(hwnd))
  SetWindowPos(hwnd,HWND_NOTOPMOST,0,0,0,0,candidateFlags);
}
void CALLBACK candidateEvent(HWINEVENTHOOK hook,DWORD event,HWND hwnd,LONG object,LONG child,DWORD,DWORD) {
 if(hook!=imeEvents || !hwnd || object!=OBJID_WINDOW || child!=CHILDID_SELF)return;
 if(event==EVENT_OBJECT_HIDE){
  if(hwnd==raisedCandidate)restoreCandidate();
  return;
 }
 if(!isSogouCandidate(hwnd) || !IsWindowVisible(hwnd))return;
 HWND active=GetForegroundWindow();
 if(GetWindowThreadProcessId(active,nullptr)!=GetCurrentThreadId() ||
    !(GetWindowLongPtrW(active,GWL_EXSTYLE)&WS_EX_TOPMOST))return;
 if(raisedCandidate && raisedCandidate!=hwnd)restoreCandidate();
 if(!(GetWindowLongPtrW(hwnd,GWL_EXSTYLE)&WS_EX_TOPMOST) &&
    SetWindowPos(hwnd,HWND_TOPMOST,0,0,0,0,candidateFlags))raisedCandidate=hwnd;
}
}
API void PaneLauncherImeWatch(int enabled) {
 if(enabled){
  if(!imeEvents)imeEvents=SetWinEventHook(EVENT_OBJECT_SHOW,EVENT_OBJECT_HIDE,nullptr,
      candidateEvent,GetCurrentProcessId(),GetCurrentThreadId(),WINEVENT_OUTOFCONTEXT);
 }else{
  if(imeEvents)UnhookWinEvent(imeEvents);
  imeEvents=nullptr;
  restoreCandidate();
 }
}
namespace {
struct Apartment { HRESULT hr=CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED); ~Apartment(){if(SUCCEEDED(hr)){CoFreeUnusedLibrariesEx(0,0);CoUninitialize();}} };
using AppCallback=void(__cdecl*)(const wchar_t*,const wchar_t*,const wchar_t*,const wchar_t*,const wchar_t*,int);
std::wstring property(IShellItem2* item,REFPROPERTYKEY key){PWSTR p=nullptr;std::wstring value;if(SUCCEEDED(item->GetString(key,&p))&&p){value=p;CoTaskMemFree(p);}return value;}
std::wstring display(IShellItem* item,SIGDN kind){PWSTR p=nullptr;std::wstring value;if(SUCCEEDED(item->GetDisplayName(kind,&p))&&p){value=p;CoTaskMemFree(p);}return value;}
HWND endpoint(){HWND h=FindWindowW(L"EVERYTHING_TASKBAR_NOTIFICATION",nullptr);return h?h:FindWindowW(L"EVERYTHING_TASKBAR_NOTIFICATION_(1.5a)",nullptr);}
struct Query {HWND target=nullptr;DWORD serial=0,limit=0,total=0;bool done=false,extended=false;std::vector<long long> sizes,dates;std::vector<DWORD> runs;DWORD fields=0x53;std::vector<std::wstring> names,folders;std::vector<int> kinds;};
bool text(COPYDATASTRUCT* c,DWORD offset,std::wstring& value){if(offset%2||offset>=c->cbData)return false;auto p=reinterpret_cast<const wchar_t*>(static_cast<const BYTE*>(c->lpData)+offset);size_t n=(c->cbData-offset)/2,i=0;while(i<n&&p[i])++i;if(i==n)return false;value.assign(p,i);return true;}
LRESULT CALLBACK replyProc(HWND h,UINT m,WPARAM w,LPARAM l){
 if(m==WM_NCCREATE)SetWindowLongPtrW(h,GWLP_USERDATA,reinterpret_cast<LONG_PTR>(reinterpret_cast<CREATESTRUCTW*>(l)->lpCreateParams));
 auto q=reinterpret_cast<Query*>(GetWindowLongPtrW(h,GWLP_USERDATA));
 if(m==WM_COPYDATA&&q){auto c=reinterpret_cast<COPYDATASTRUCT*>(l);if(reinterpret_cast<HWND>(w)!=q->target||c->dwData!=q->serial||!c->lpData||c->cbData<(q->extended?20u:28u)||c->cbData>4*1024*1024)return FALSE;
  auto d=static_cast<const DWORD*>(c->lpData);
  if(q->extended){
   DWORD n=d[1];if(n>q->limit||n>(c->cbData-20)/8||(n>0&&d[3]!=q->fields))return FALSE;
   auto bytes=static_cast<const BYTE*>(c->lpData);
   for(DWORD i=0;i<n;i++){
    DWORD offset=d[6+2*i];std::wstring name,folder;
    auto read=[&](std::wstring& value){if(offset>c->cbData-4)return false;DWORD length;memcpy(&length,bytes+offset,4);offset+=4;if(length>(c->cbData-offset)/2||2ull*(length+1)>c->cbData-offset)return false;value.assign(reinterpret_cast<const wchar_t*>(bytes+offset),length);offset+=2*(length+1);return true;};
    bool withRuns=(q->fields&0x400)!=0;
    if(!read(name)||!read(folder)||offset>c->cbData-(withRuns?20:16))return FALSE;
    if(withRuns){DWORD runs;memcpy(&runs,bytes+offset+16,4);q->runs.push_back(runs);}
    long long size,date;memcpy(&size,bytes+offset,8);memcpy(&date,bytes+offset+8,8);
    q->names.push_back(name);q->folders.push_back(folder);q->kinds.push_back((d[5+2*i]&1)?1:0);q->sizes.push_back(size);q->dates.push_back(date);
   }q->total=d[0];q->done=true;return TRUE;
  }
  DWORD n=d[5];if(n>q->limit||28+12*n>c->cbData)return FALSE;
  for(DWORD i=0;i<n;i++){std::wstring name,folder;if(!text(c,d[8+3*i],name)||!text(c,d[9+3*i],folder))return FALSE;q->names.push_back(name);q->folders.push_back(folder);q->kinds.push_back((d[7+3*i]&1)?1:0);}q->done=true;return TRUE;
 }return DefWindowProcW(h,m,w,l);
}
}
API int PaneLauncherEnumerate(AppCallback callback){
 Apartment apartment;ComPtr<IShellItem> apps;HRESULT hr=SHCreateItemFromParsingName(L"shell:AppsFolder",nullptr,IID_PPV_ARGS(&apps));if(FAILED(hr))return static_cast<int>(hr);
 ComPtr<IEnumShellItems> items;hr=apps->BindToHandler(nullptr,BHID_EnumItems,IID_PPV_ARGS(&items));if(FAILED(hr))return static_cast<int>(hr);
 ComPtr<IShellItem> item;
 while(items->Next(1,&item,nullptr)==S_OK){ComPtr<IShellItem2> props;item.As(&props);if(props){auto name=display(item.Get(),SIGDN_NORMALDISPLAY),parsing=display(item.Get(),SIGDN_DESKTOPABSOLUTEPARSING);auto id=property(props.Get(),PKEY_AppUserModel_ID),target=property(props.Get(),PKEY_Link_TargetParsingPath);callback(name.c_str(),id.c_str(),target.c_str(),L"",parsing.c_str(),0);}item.Reset();}
 for(auto known:{FOLDERID_Programs,FOLDERID_CommonPrograms}){PWSTR root=nullptr;if(FAILED(SHGetKnownFolderPath(known,0,nullptr,&root)))continue;std::error_code error;
  for(std::filesystem::recursive_directory_iterator it(root,std::filesystem::directory_options::skip_permission_denied,error),end;it!=end;it.increment(error)){
   if(error){error.clear();continue;}auto path=it->path();if(_wcsicmp(path.extension().c_str(),L".lnk")!=0)continue;
   ComPtr<IShellLinkW> link;ComPtr<IPersistFile> file;if(FAILED(CoCreateInstance(CLSID_ShellLink,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&link)))||FAILED(link.As(&file))||FAILED(file->Load(path.c_str(),STGM_READ)))continue;
   wchar_t target[32768]{},args[32768]{};link->GetPath(target,32768,nullptr,SLGP_RAWPATH);link->GetArguments(args,32768);ComPtr<IShellItem2> props;std::wstring id;if(SUCCEEDED(SHCreateItemFromParsingName(path.c_str(),nullptr,IID_PPV_ARGS(&props))))id=property(props.Get(),PKEY_AppUserModel_ID);
   auto name=props?display(props.Get(),SIGDN_NORMALDISPLAY):path.stem().wstring();
   callback(name.c_str(),id.c_str(),target,args,path.c_str(),1);
  }CoTaskMemFree(root);
 }return 0;
}
// 只读快捷方式本身的路径和目录标志，不调用 Resolve（离线目标不能触发查找）。
API int PaneRecentLink(const wchar_t* path,wchar_t* target,int capacity,int* directory){
 HRESULT hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
 if(FAILED(hr)&&hr!=RPC_E_CHANGED_MODE)return 0;
 int found=0;
 {
  ComPtr<IShellLinkW> link;ComPtr<IPersistFile> file;WIN32_FIND_DATAW data{};
  if(SUCCEEDED(CoCreateInstance(CLSID_ShellLink,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&link)))&&
     SUCCEEDED(link.As(&file))&&SUCCEEDED(file->Load(path,STGM_READ))&&
     link->GetPath(target,capacity,&data,SLGP_RAWPATH)==S_OK&&target[0]){
   *directory=(data.dwFileAttributes&FILE_ATTRIBUTE_DIRECTORY)!=0;
   found=1;
  }
 }
 if(SUCCEEDED(hr))CoUninitialize();
 return found;
}
// 只读本地快捷方式，不调用 Resolve。目标发生变化或需要 Shell 语义时交回系统。
API int PaneLauncherPlainShortcut(const wchar_t* path,const wchar_t* expected,wchar_t* directory,wchar_t* arguments){
 Apartment apartment;
 ComPtr<IShellLinkW> link;
 ComPtr<IPersistFile> file;
 ComPtr<IShellLinkDataList> data;
 DWORD flags=0;
 int show=0;
 wchar_t target[32768]{};
 if(FAILED(CoCreateInstance(CLSID_ShellLink,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&link)))||
    FAILED(link.As(&file))||FAILED(file->Load(path,STGM_READ))||
    FAILED(link.As(&data))||FAILED(data->GetFlags(&flags))||(flags&(SLDF_RUNAS_USER|SLDF_HAS_DARWINID))||
    FAILED(link->GetShowCmd(&show))||show!=SW_SHOWNORMAL||
    link->GetPath(target,32768,nullptr,SLGP_RAWPATH)!=S_OK||_wcsicmp(target,expected)!=0||
    FAILED(link->GetWorkingDirectory(directory,32768))||!directory[0]||
    FAILED(link->GetArguments(arguments,32768)))return 0;
 return 1;
}
// 保留枚举的旧目标用于稳定 Id；规范化目标、参数和图标位置单独返回。
API int PaneLauncherResolveEntry(const wchar_t* parsing,wchar_t* target,wchar_t* args,wchar_t* icon,int* iconIndex,wchar_t* startLink){
 ComPtr<IShellItem2> item;if(FAILED(SHCreateItemFromParsingName(parsing,nullptr,IID_PPV_ARGS(&item))))return 0;
 auto t=property(item.Get(),PKEY_Link_TargetParsingPath),a=property(item.Get(),PKEY_Link_Arguments);
 std::wstring shortcut=parsing;PROPERTYKEY key{};PROPVARIANT value{};
 if(SUCCEEDED(PSGetPropertyKeyFromName(L"System.AppUserModel.BestShortcut",&key))&&SUCCEEDED(item->GetProperty(key,&value))){
  if(value.vt==(VT_VECTOR|VT_UI1)&&value.caub.cElems>=2){ComPtr<IShellItem> best;if(SUCCEEDED(SHCreateItemFromIDList(reinterpret_cast<PCIDLIST_ABSOLUTE>(value.caub.pElems),IID_PPV_ARGS(&best))))shortcut=display(best.Get(),SIGDN_FILESYSPATH);}
 }PropVariantClear(&value);
 std::wstring location;int index=0;auto ext=std::filesystem::path(shortcut).extension().wstring();
 if(_wcsicmp(ext.c_str(),L".lnk")==0){
  if(startLink && shortcut.size()<32768)wcscpy_s(startLink,32768,shortcut.c_str());
  ComPtr<IShellLinkW> link;ComPtr<IPersistFile> file;
  if(SUCCEEDED(CoCreateInstance(CLSID_ShellLink,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&link)))&&SUCCEEDED(link.As(&file))&&SUCCEEDED(file->Load(shortcut.c_str(),STGM_READ))){
   wchar_t buffer[32768]{};link->GetPath(buffer,32768,nullptr,SLGP_RAWPATH);if(buffer[0])t=buffer;
   else {PIDLIST_ABSOLUTE pidl=nullptr;if(SUCCEEDED(link->GetIDList(&pidl))&&pidl){ComPtr<IShellItem> dest;if(SUCCEEDED(SHCreateItemFromIDList(pidl,IID_PPV_ARGS(&dest))))t=display(dest.Get(),SIGDN_DESKTOPABSOLUTEPARSING);CoTaskMemFree(pidl);}}
   buffer[0]=0;link->GetArguments(buffer,32768);a=buffer;buffer[0]=0;link->GetIconLocation(buffer,32768,&index);location=buffer;
  }
 }else if(_wcsicmp(ext.c_str(),L".url")==0){wchar_t buffer[32768]{};GetPrivateProfileStringW(L"InternetShortcut",L"IconFile",L"",buffer,32768,shortcut.c_str());location=buffer;index=GetPrivateProfileIntW(L"InternetShortcut",L"IconIndex",0,shortcut.c_str());}
 // 部分桌面注册没有 BestShortcut，但直接提供完整可执行文件位置。
 // 相对路径可能依赖包或工作目录，不能据此认定两个应用相同。
 if(t.empty()){
  PROPERTYKEY executableKey{};
  if(SUCCEEDED(PSGetPropertyKeyFromName(L"System.AppUserModel.Exe",&executableKey))){
   auto executable=property(item.Get(),executableKey);wchar_t full[32768]{};
   DWORD length=ExpandEnvironmentStringsW(executable.c_str(),full,32768);
   if(length>0&&length<=32768&&std::filesystem::path(full).is_absolute()&&_wcsicmp(std::filesystem::path(full).extension().c_str(),L".exe")==0)t=full;
  }
 }
 if(location.empty()){
  PIDLIST_ABSOLUTE pidl=nullptr;if(SUCCEEDED(SHParseDisplayName(parsing,nullptr,&pidl,0,nullptr))){ComPtr<IShellFolder> parent;PCUITEMID_CHILD child=nullptr;
   if(SUCCEEDED(SHBindToParent(pidl,IID_PPV_ARGS(&parent),&child))){ComPtr<IExtractIconW> extract;if(SUCCEEDED(parent->GetUIObjectOf(nullptr,1,&child,IID_IExtractIconW,nullptr,&extract))){wchar_t buffer[32768]{};UINT flags=0;int resourceIndex=0;if(SUCCEEDED(extract->GetIconLocation(0,buffer,32768,&resourceIndex,&flags))&&!(flags&GIL_NOTFILENAME)){location=buffer;index=resourceIndex;}}}
   CoTaskMemFree(pidl);
  }
 }
 if(location.empty()){location=t;index=0;}
 wchar_t expanded[32768]{};ExpandEnvironmentStringsW(location.c_str(),expanded,32768);
 wcscpy_s(target,32768,t.c_str());wcscpy_s(args,32768,a.c_str());wcscpy_s(icon,32768,expanded);*iconIndex=index;return 1;
}
API int PaneLauncherResolve(const wchar_t* parsing,wchar_t* target,wchar_t* args,wchar_t* icon,int* iconIndex){
 return PaneLauncherResolveEntry(parsing,target,args,icon,iconIndex,nullptr);
}
// 通过包完整名称取得带版本的目录，用于图标缓存失效。
API int PaneLauncherPackagePath(const wchar_t* id,wchar_t* output,int capacity){
 std::wstring family(id);auto bang=family.find(L'!');if(bang==std::wstring::npos)return 0;family.resize(bang);
 UINT32 count=0,length=0;LONG result=GetPackagesByPackageFamily(family.c_str(),&count,nullptr,&length,nullptr);
 if(result!=ERROR_INSUFFICIENT_BUFFER||!count)return 0;
 std::vector<PWSTR> names(count);std::vector<wchar_t> buffer(length);
 if(GetPackagesByPackageFamily(family.c_str(),&count,names.data(),&length,buffer.data())!=ERROR_SUCCESS)return 0;
 for(UINT32 i=0;i<count;i++){UINT32 size=static_cast<UINT32>(capacity);if(GetPackagePathByFullName(names[i],&size,output)==ERROR_SUCCESS)return 1;}return 0;
}
static int shellIcon(const wchar_t* parsing,const wchar_t* output,int size){
 Apartment apartment;
 ComPtr<IShellItemImageFactory> item;HRESULT found=SHCreateItemFromParsingName(parsing,nullptr,IID_PPV_ARGS(&item));if(FAILED(found))return static_cast<int>(found);
 HBITMAP bitmap=nullptr;found=item->GetImage({size,size},SIIGBF_ICONONLY,&bitmap);if(FAILED(found))return static_cast<int>(found);
 ComPtr<IWICImagingFactory> factory;ComPtr<IWICBitmap> image;ComPtr<IWICStream> stream;ComPtr<IWICBitmapEncoder> encoder;ComPtr<IWICBitmapFrameEncode> frame;
 HRESULT hr=CoCreateInstance(CLSID_WICImagingFactory,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&factory));
 if(SUCCEEDED(hr))hr=factory->CreateBitmapFromHBITMAP(bitmap,nullptr,WICBitmapUsePremultipliedAlpha,&image);
 if(SUCCEEDED(hr))hr=factory->CreateStream(&stream);if(SUCCEEDED(hr))hr=stream->InitializeFromFilename(output,GENERIC_WRITE);
 if(SUCCEEDED(hr))hr=factory->CreateEncoder(GUID_ContainerFormatPng,nullptr,&encoder);if(SUCCEEDED(hr))hr=encoder->Initialize(stream.Get(),WICBitmapEncoderNoCache);
 if(SUCCEEDED(hr))hr=encoder->CreateNewFrame(&frame,nullptr);if(SUCCEEDED(hr))hr=frame->Initialize(nullptr);
 // 文件图标固定输出 64 px；Shell 可能只返回较小的原始图标，保留 alpha 后缩放。
 ComPtr<IWICBitmapScaler> scaled;
 if(SUCCEEDED(hr)&&size==64)hr=factory->CreateBitmapScaler(&scaled);
 if(SUCCEEDED(hr)&&scaled)hr=scaled->Initialize(image.Get(),64,64,WICBitmapInterpolationModeFant);
 if(SUCCEEDED(hr))hr=frame->WriteSource(scaled?static_cast<IWICBitmapSource*>(scaled.Get()):static_cast<IWICBitmapSource*>(image.Get()),nullptr);if(SUCCEEDED(hr))hr=frame->Commit();if(SUCCEEDED(hr))hr=encoder->Commit();DeleteObject(bitmap);return SUCCEEDED(hr)?1:static_cast<int>(hr);
}
API int PaneLauncherIcon(const wchar_t* parsing,const wchar_t* output){return shellIcon(parsing,output,256);}
API int PaneFileIcon(const wchar_t* path,const wchar_t* output){return shellIcon(path,output,64);}
API int PaneEverythingVersion(int* version){auto h=endpoint();if(!h)return 0;for(int i=0;i<4;i++){DWORD_PTR v=0;if(!SendMessageTimeoutW(h,WM_USER,static_cast<WPARAM>(i),0,SMTO_ABORTIFHUNG,30,&v))return -1;version[i]=static_cast<int>(v);}return version[0]>1||(version[0]==1&&version[1]>=4)?1:-1;}
static int waitReply(Query& q,ULONGLONG start,DWORD timeout,HANDLE cancel){
 for(;;){
  if(cancel&&WaitForSingleObject(cancel,0)==WAIT_OBJECT_0)return -3;
  if(q.done)return 1;
  auto elapsed=GetTickCount64()-start;if(elapsed>=timeout)return -2;
  auto result=MsgWaitForMultipleObjects(cancel?1:0,cancel?&cancel:nullptr,FALSE,static_cast<DWORD>(timeout-elapsed),QS_ALLINPUT);
  if(result==WAIT_FAILED)return -1;
  MSG msg;while(PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)){TranslateMessage(&msg);DispatchMessageW(&msg);}
 }
}
static int sendQuery(Query& q,HWND receiver,COPYDATASTRUCT& packet,DWORD timeout,HANDLE cancel){
 DWORD_PTR accepted=0;
 auto start=GetTickCount64();
 SetLastError(ERROR_SUCCESS);
 auto sent=SendMessageTimeoutW(q.target,WM_COPYDATA,reinterpret_cast<WPARAM>(receiver),
     reinterpret_cast<LPARAM>(&packet),SMTO_ABORTIFHUNG,timeout,&accepted);
 // 对方可能在处理请求期间同步回包，此时查询已经完成。
 if(q.done)return 1;
 if(!sent)return GetLastError()==ERROR_TIMEOUT?-2:-1;
 if(!accepted)return -1;
 return waitReply(q,start,timeout,cancel);
}
using FileCallback=void(__cdecl*)(const wchar_t*,const wchar_t*,int);
API int PaneEverythingQuery(const wchar_t* query,int limit,FileCallback callback){
 Query q;q.target=endpoint();if(!q.target)return 0;static std::atomic<DWORD> serial=0;q.serial=++serial;q.limit=static_cast<DWORD>(limit);
 WNDCLASSW wc{};wc.lpfnWndProc=replyProc;wc.hInstance=GetModuleHandleW(nullptr);wc.lpszClassName=L"PaneLauncherReply";RegisterClassW(&wc);
 HWND h=CreateWindowW(wc.lpszClassName,L"",0,0,0,0,0,HWND_MESSAGE,nullptr,wc.hInstance,&q);if(!h)return -1;
 size_t bytes=(wcslen(query)+1)*2;std::vector<BYTE> payload(20+bytes);DWORD header[5]={static_cast<DWORD>(reinterpret_cast<ULONG_PTR>(h)),q.serial,0,0,q.limit};memcpy(payload.data(),header,20);memcpy(payload.data()+20,query,bytes);
 COPYDATASTRUCT c{2,static_cast<DWORD>(payload.size()),payload.data()};
 int result=sendQuery(q,h,c,150,nullptr);
 DestroyWindow(h);if(result!=1)return result;for(size_t i=0;i<q.names.size();i++)callback(q.names[i].c_str(),q.folders[i].c_str(),q.kinds[i]);return static_cast<int>(q.names.size());
}
// QUERY2 字段与布局依据 Everything SDK 的 everything_ipc.h。
using FilePageCallback=void(__cdecl*)(const wchar_t*,const wchar_t*,int,long long,long long,DWORD);
static int queryPage(HWND target,const wchar_t* query,int offset,int limit,int sort,FilePageCallback callback,int* total,DWORD timeout,HANDLE cancel,int* info){
 Query q;q.extended=true;q.target=target;if(!q.target)return 0;
 wchar_t name[80]{};GetClassNameW(q.target,name,80);info[0]=wcscmp(name,L"EVERYTHING_TASKBAR_NOTIFICATION")==0?1:2;
 static std::atomic<DWORD> serial=100000;q.serial=++serial;q.limit=static_cast<DWORD>(limit);
 WNDCLASSW wc{};wc.lpfnWndProc=replyProc;wc.hInstance=GetModuleHandleW(nullptr);wc.lpszClassName=L"PaneFilesReply";RegisterClassW(&wc);
 HWND h=CreateWindowW(wc.lpszClassName,L"",0,0,0,0,0,HWND_MESSAGE,nullptr,wc.hInstance,&q);if(!h)return -1;
 size_t bytes=(wcslen(query)+1)*2;std::vector<BYTE> payload(28+bytes);
 // 只在按运行次数排序时请求 QUERY2 的 RUN_COUNT，保持普通搜索的包大小。
 if(sort==19||sort==20)q.fields|=0x400;
 DWORD header[7]={static_cast<DWORD>(reinterpret_cast<ULONG_PTR>(h)),q.serial,0,static_cast<DWORD>(offset),q.limit,q.fields,static_cast<DWORD>(sort)};
 memcpy(payload.data(),header,28);memcpy(payload.data()+28,query,bytes);
 COPYDATASTRUCT c{18,static_cast<DWORD>(payload.size()),payload.data()};
 int result=sendQuery(q,h,c,timeout,cancel);
 DestroyWindow(h);
 if(result!=-3){
  for(int i=0;i<4;++i){DWORD_PTR part=0;if(!SendMessageTimeoutW(q.target,WM_USER,i,0,SMTO_ABORTIFHUNG,10,&part))break;info[i+1]=static_cast<int>(part);}
 }
 if(result!=1)return result;*total=static_cast<int>((std::min)(q.total,static_cast<DWORD>(INT_MAX)));
 for(size_t i=0;i<q.names.size();i++)callback(q.names[i].c_str(),q.folders[i].c_str(),q.kinds[i],q.sizes[i],q.dates[i],q.runs.empty()?0:q.runs[i]);return 1;
}
API int PaneEverythingPage(const wchar_t* query,int offset,int limit,int sort,FilePageCallback callback,int* total,DWORD timeout,HANDLE cancel,int* info){
 return queryPage(endpoint(),query,offset,limit,sort,callback,total,timeout,cancel,info);
}
namespace {
// 「打开方式」对话框在自己的线程里运行：调用方立即得到已受理，用户选多久都不会占用打开槽位。
DWORD WINAPI openWithDialog(void* parameter){
 auto* request=static_cast<std::wstring*>(parameter);
 HMODULE module=nullptr;
 GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS,reinterpret_cast<LPCWSTR>(&openWithDialog),&module);
 {
  Apartment apartment;
  OPENASINFO info{request->c_str(),nullptr,static_cast<OPEN_AS_INFO_FLAGS>(OAIF_EXEC|OAIF_ALLOW_REGISTRATION|OAIF_REGISTER_EXT)};
  SHOpenWithDialog(nullptr,&info);
 }
 delete request;
 if(module)FreeLibraryAndExitThread(module,0);
 return 0;
}
int launcherOpen(const wchar_t* target,int packaged){
 Apartment apartment;AllowSetForegroundWindow(ASFW_ANY);
 if(packaged){ComPtr<IApplicationActivationManager> manager;DWORD pid=0;if(FAILED(CoCreateInstance(CLSID_ApplicationActivationManager,nullptr,CLSCTX_LOCAL_SERVER,IID_PPV_ARGS(&manager))))return 0;CoAllowSetForegroundWindow(manager.Get(),nullptr);auto hr=manager->ActivateApplication(target,nullptr,AO_NONE,&pid);if(SUCCEEDED(hr)&&pid)AllowSetForegroundWindow(pid);return SUCCEEDED(hr);}
 // 文件属性查询也在受限工作线程内，网络路径不可达时不会占住调用者。
 DWORD attributes=GetFileAttributesW(target);
 if(attributes!=INVALID_FILE_ATTRIBUTES&&(attributes&FILE_ATTRIBUTE_DIRECTORY)){
  wchar_t windows[32768]{};UINT length=GetWindowsDirectoryW(windows,32768);
  if(!length||length>=32768)return 0;
  std::wstring explorer=std::wstring(windows)+L"\\explorer.exe",folder=target;
  const auto root=std::filesystem::path(folder).root_path().wstring();
  while(folder.size()>root.size()&&(folder.back()==L'\\'||folder.back()==L'/'))folder.pop_back();
  // Explorer 使用自己的命令行解析器，根目录保留原来的单个分隔符。
  std::wstring command=L"\""+explorer+L"\" \""+folder+L"\"";
  STARTUPINFOW startup{sizeof(startup)};PROCESS_INFORMATION process{};
  if(!CreateProcessW(explorer.c_str(),command.data(),nullptr,nullptr,FALSE,0,nullptr,nullptr,&startup,&process))return 0;
  AllowSetForegroundWindow(process.dwProcessId);CloseHandle(process.hThread);CloseHandle(process.hProcess);return 1;
 }
 // 本地文件以父目录作为工作目录，避免便携程序或脚本继承 Pane 安装目录。
 std::wstring directory;
 if(wcsncmp(target,L"::",2)!=0&&_wcsnicmp(target,L"shell:",6)!=0&&wcsstr(target,L"://")==nullptr){
  std::error_code ec;
  auto parent=std::filesystem::path(target).parent_path();
  if(!parent.empty()&&std::filesystem::is_directory(parent,ec))directory=parent.wstring();
 }
 SHELLEXECUTEINFOW info{sizeof(info)};info.fMask=SEE_MASK_NOCLOSEPROCESS|SEE_MASK_NOASYNC|SEE_MASK_FLAG_NO_UI;info.lpVerb=L"open";info.lpFile=target;info.lpDirectory=directory.empty()?nullptr:directory.c_str();info.nShow=SW_SHOWNORMAL;
 PIDLIST_ABSOLUTE item=nullptr;if(wcsncmp(target,L"::",2)==0&&SUCCEEDED(SHParseDisplayName(target,nullptr,&item,0,nullptr))){info.fMask|=SEE_MASK_IDLIST;info.lpIDList=item;info.lpFile=nullptr;}
 bool ok=false;DWORD error=ERROR_SUCCESS;INT_PTR shellError=0;
 auto action=pane::LauncherOpenAction::Open;
 while(action!=pane::LauncherOpenAction::Stop){
  info.lpVerb=pane::launcherOpenVerb(action);
  // openas 重试必须允许系统弹出「打开方式」对话框，否则无关联时仍静默失败。
  info.fMask=pane::launcherOpenShowsDialog(action)?info.fMask&~SEE_MASK_FLAG_NO_UI:info.fMask|SEE_MASK_FLAG_NO_UI;
  info.hInstApp=nullptr;info.hProcess=nullptr;
  SetLastError(ERROR_SUCCESS);ok=ShellExecuteExW(&info)!=0;error=ok?ERROR_SUCCESS:GetLastError();
  shellError=ok?0:reinterpret_cast<INT_PTR>(info.hInstApp);
  auto next=pane::nextLauncherOpenAction(action,ok,error,shellError,wcsncmp(target,L"::",2)==0);
  if(info.hProcess){if(ok)AllowSetForegroundWindow(GetProcessId(info.hProcess));CloseHandle(info.hProcess);}
  action=next;
 }
 // shell: 开头的位置（含未打包应用在「应用」文件夹里的条目）：部分 Windows 10 不接受字符串形式，
 // 改用解析出的项目列表重试，与在资源管理器里双击同一项一致。
 const bool shellTarget=wcsncmp(target,L"::",2)==0||_wcsnicmp(target,L"shell:",6)==0;
 if(!ok&&shellTarget&&!(info.fMask&SEE_MASK_IDLIST)){
  PIDLIST_ABSOLUTE parsed=nullptr;
  if(SUCCEEDED(SHParseDisplayName(target,nullptr,&parsed,0,nullptr))){
   info.fMask|=SEE_MASK_IDLIST;info.lpIDList=parsed;info.lpFile=nullptr;info.lpVerb=L"open";info.hInstApp=nullptr;info.hProcess=nullptr;
   SetLastError(ERROR_SUCCESS);ok=ShellExecuteExW(&info)!=0;error=ok?ERROR_SUCCESS:GetLastError();shellError=ok?0:reinterpret_cast<INT_PTR>(info.hInstApp);
   if(info.hProcess){if(ok)AllowSetForegroundWindow(GetProcessId(info.hProcess));CloseHandle(info.hProcess);info.hProcess=nullptr;}
   CoTaskMemFree(parsed);
  }
  // 最后交给资源管理器（它认识所有 shell: 位置）；进程启动即视为已受理。
  if(!ok){
   wchar_t windows[32768]{};UINT length=GetWindowsDirectoryW(windows,32768);
   if(length&&length<32768){
    std::wstring explorer=std::wstring(windows)+L"\\explorer.exe",command=L"\""+explorer+L"\" \""+target+L"\"";
    STARTUPINFOW startup{sizeof(startup)};PROCESS_INFORMATION process{};
    if(CreateProcessW(explorer.c_str(),command.data(),nullptr,nullptr,FALSE,0,nullptr,nullptr,&startup,&process)){
     AllowSetForegroundWindow(process.dwProcessId);CloseHandle(process.hThread);CloseHandle(process.hProcess);ok=true;
    }
   }
  }
 }
 error=pane::launcherOpenError(error,shellError);
 CoTaskMemFree(item);
 if(ok)return 1;
 // 没有默认程序的文件：openas 仍未弹出时，直接调系统「打开方式」对话框。对话框独立于本次打开，
 // 不占打开槽位，也不会因为用户挑选较久被当成超时。
 if(error==ERROR_NO_ASSOCIATION&&!shellTarget){
  auto* request=new std::wstring(target);HMODULE module=nullptr;
  if(GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS,reinterpret_cast<LPCWSTR>(&openWithDialog),&module)){
   HANDLE thread=CreateThread(nullptr,0,openWithDialog,request,0,nullptr);
   if(thread){CloseHandle(thread);return 1;}
   FreeLibrary(module);
  }
  delete request;
 }
 // 透传精确 Win32 错误码（超时/无关联/拒绝访问等），供上层区分失败原因；取消仍保留 -1223。
 return error!=ERROR_SUCCESS?-static_cast<int>(error):0;
}
}
namespace {
struct WindowQuery {
 const wchar_t* identity;
 const wchar_t* resolved;
 bool packaged;
 void (__stdcall *found)(HWND);
};
BOOL CALLBACK matchAppWindow(HWND window,LPARAM data){
 if(!IsWindowVisible(window))return TRUE;
 const auto style=GetWindowLongPtrW(window,GWL_EXSTYLE);
 if((style&WS_EX_TOOLWINDOW)||(!(style&WS_EX_APPWINDOW)&&((style&WS_EX_NOACTIVATE)||GetWindow(window,GW_OWNER))))return TRUE;
 DWORD cloaked=0;
 if(SUCCEEDED(DwmGetWindowAttribute(window,DWMWA_CLOAKED,&cloaked,sizeof(cloaked)))&&cloaked)return TRUE;
 // 桌面和任务栏同属资源管理器，也没有应用任务栏按钮。
 if(window==GetShellWindow())return TRUE;
 wchar_t cls[64]{};
 GetClassNameW(window,cls,64);
 if(wcscmp(cls,L"Shell_TrayWnd")==0||wcscmp(cls,L"Shell_SecondaryTrayWnd")==0||wcscmp(cls,L"WorkerW")==0)return TRUE;
 auto& query=*reinterpret_cast<WindowQuery*>(data);
 if(query.packaged){
  ComPtr<IPropertyStore> properties;
  PROPVARIANT value{};
  if(SUCCEEDED(SHGetPropertyStoreForWindow(window,IID_PPV_ARGS(&properties))) &&
     SUCCEEDED(properties->GetValue(PKEY_AppUserModel_ID,&value)) && value.vt==VT_LPWSTR && value.pwszVal){
   bool match=_wcsicmp(value.pwszVal,query.identity)==0;
   PropVariantClear(&value);
   if(match)query.found(window);
   return TRUE;
  }
  PropVariantClear(&value);
 }
 DWORD pid=0;GetWindowThreadProcessId(window,&pid);
 HANDLE process=OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,FALSE,pid);
 if(!process)return TRUE;
 wchar_t identity[32768];DWORD count=32768;UINT32 appIdCount=32768;
 bool known=query.packaged?GetApplicationUserModelId(process,&appIdCount,identity)==ERROR_SUCCESS:
     QueryFullProcessImageNameW(process,0,identity,&count)!=FALSE;
 CloseHandle(process);
 if(known && (_wcsicmp(identity,query.identity)==0 ||
              (query.resolved && _wcsicmp(identity,query.resolved)==0)))query.found(window);
 return TRUE;
}
}
API void PaneFindAppWindows(const wchar_t* identity,int packaged,void (__stdcall *found)(HWND)){
 // 只有打包应用需要窗口属性存储。桌面程序查窗不初始化和卸载 COM。
 std::optional<Apartment> apartment;
 if(packaged)apartment.emplace();
 // QueryFullProcessImageName 返回实际路径，Scoop current 和普通目录联接则保留在索引中。
 // 每次查窗只解析一次本地目标，不能改写用于启动的路径、参数或版本隔离目录。
 wchar_t path[32768]{};
 const wchar_t* resolved=nullptr;
 if(!packaged && identity && identity[0] && identity[1]==L':' && identity[2]==L'\\'){
  wchar_t root[]={identity[0],L':',L'\\',0};
  if(GetDriveTypeW(root)==DRIVE_FIXED){
   HANDLE file=CreateFileW(identity,0,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,
                           nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr);
   if(file!=INVALID_HANDLE_VALUE){
    DWORD size=GetFinalPathNameByHandleW(file,path,32768,FILE_NAME_NORMALIZED|VOLUME_NAME_DOS);
    CloseHandle(file);
    if(size>6 && size<32768 && wcsncmp(path,L"\\\\?\\",4)==0 && path[5]==L':')resolved=path+4;
   }
  }
 }
 WindowQuery query{identity,resolved,packaged!=0,found};
 EnumDesktopWindows(GetThreadDesktop(GetCurrentThreadId()),matchAppWindow,reinterpret_cast<LPARAM>(&query));
}
API int PaneLauncherOpen(const wchar_t* target,int packaged){
 if(!target||!*target)return 0;
 // 保持工作槽存活到进程结束，超时任务仍可能引用它。
 static auto* operation=new BoundedOpen;
 // 模式 2 只由内置系统组件入口使用，允许用户在 UAC 中停留；普通文件放宽到 15 秒，
  // 避免 Win10 慢应用（Electron/IDE）、SmartScreen 或 UAC 弹窗超过旧 5 秒上限被误判失败。
  try {
  bool timedOut=false,busy=false;
  int rc=operation->run([value=std::wstring(target),packaged]{return launcherOpen(value.c_str(),packaged==1);},packaged==2?INFINITE:15000,&timedOut,&busy);
  // 槽位已满（之前的打开还卡在系统调用里）与超时、失败分开上报，上层提示「稍后重试」而不是笼统的失败。
  return busy?-static_cast<int>(ERROR_BUSY):timedOut?-static_cast<int>(ERROR_TIMEOUT):rc;
  }
 catch(...) {return 0;}
}
API int PaneLauncherReveal(const wchar_t* path){Apartment apartment;PIDLIST_ABSOLUTE item=nullptr;if(FAILED(SHParseDisplayName(path,nullptr,&item,0,nullptr)))return 0;auto hr=SHOpenFolderAndSelectItems(item,0,nullptr,0);CoTaskMemFree(item);return SUCCEEDED(hr);}
extern "C" int PaneClipWrite(const wchar_t*,const wchar_t*,const wchar_t*,int,int);
API int PaneLauncherCopy(const wchar_t* value,int mode){return PaneClipWrite(value,nullptr,nullptr,0,mode); }
API int PaneLauncherCommand(int command){
 if(command==0)return LockWorkStation();if(command==1)return SetSuspendState(FALSE,FALSE,FALSE);
 if(command==5)return ExitWindowsEx(EWX_LOGOFF,SHTDN_REASON_MAJOR_APPLICATION|SHTDN_REASON_FLAG_PLANNED);
 if(command==6)return SetSuspendState(TRUE,FALSE,FALSE);
 if(command==4)return SUCCEEDED(SHEmptyRecycleBinW(nullptr,nullptr,0));
 if(command!=2&&command!=3)return 0;
 HANDLE token=nullptr;if(!OpenProcessToken(GetCurrentProcess(),TOKEN_ADJUST_PRIVILEGES|TOKEN_QUERY,&token))return 0;
 TOKEN_PRIVILEGES privileges{},previous{};DWORD size=sizeof(previous);privileges.PrivilegeCount=1;LookupPrivilegeValueW(nullptr,L"SeShutdownPrivilege",&privileges.Privileges[0].Luid);privileges.Privileges[0].Attributes=SE_PRIVILEGE_ENABLED;
 SetLastError(0);bool enabled=AdjustTokenPrivileges(token,FALSE,&privileges,sizeof(previous),&previous,&size)&&GetLastError()==ERROR_SUCCESS;
 bool ok=enabled&&ExitWindowsEx(command==2?EWX_REBOOT:EWX_POWEROFF,SHTDN_REASON_MAJOR_APPLICATION|SHTDN_REASON_FLAG_PLANNED);if(enabled)AdjustTokenPrivileges(token,FALSE,&previous,0,nullptr,nullptr);CloseHandle(token);return ok;
}
