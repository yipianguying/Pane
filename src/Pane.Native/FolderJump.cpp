#define NOMINMAX
#include <windows.h>
#include <dwmapi.h>
#pragma comment(lib,"dwmapi.lib")
#pragma comment(lib,"version.lib")
#include <exdisp.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <commctrl.h>
#include <oleacc.h>
#pragma comment(lib,"oleacc.lib")
#include <wrl/client.h>
#include <thread>
#include <mutex>
#include <map>
#include <memory>
#include <set>
#include <functional>
#include "FolderJumpPolicy.h"
using Microsoft::WRL::ComPtr;
using namespace pane::folderjump;
#define API extern "C" __declspec(dllexport)
namespace {
struct Apartment { HRESULT hr=CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED);~Apartment(){if(SUCCEEDED(hr))CoUninitialize();} };
std::wstring Class(HWND h){wchar_t text[128]{};GetClassNameW(h,text,128);return text;}
std::wstring ProcessFileName(HWND h){
    DWORD pid=0;GetWindowThreadProcessId(h,&pid);if(!pid)return {};
    HANDLE process=OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,FALSE,pid);if(!process)return {};
    std::wstring path(32768,L'\0');DWORD length=static_cast<DWORD>(path.size());
    bool ok=QueryFullProcessImageNameW(process,0,path.data(),&length)!=FALSE;
    CloseHandle(process);if(!ok)return {};
    path.resize(length);
    return ToLowerAscii(PathFindFileNameW(path.c_str()));
}
bool ReadFilename(HWND edit,std::wstring& text,UINT timeout=50);
std::vector<Control> CollectControls(HWND h){
    std::vector<Control> children;
    EnumChildWindows(h,[](HWND child,LPARAM data)->BOOL{
        auto& list=*reinterpret_cast<std::vector<Control>*>(data);
        list.push_back({child,GetParent(child),Class(child),GetDlgCtrlID(child),IsWindowVisible(child)!=FALSE,static_cast<DWORD>(GetWindowLongPtrW(child,GWL_STYLE)),{}});
        return TRUE;
    },reinterpret_cast<LPARAM>(&children));
    return children;
}
HWND Filename(HWND h){
    if(Class(h)!=L"#32770")return nullptr;
    auto children=CollectControls(h);
    return pane::folderjump::Filename(L"#32770",children);
}
DialogTarget ResolveDialog(HWND h){
    if(!h||Class(h)!=L"#32770")return {};
    auto children=CollectControls(h);
    if(HWND edit=pane::folderjump::Filename(L"#32770",children))return {DialogKind::FileDialog,edit,nullptr,false};
    auto proc=ProcessFileName(h);
    if(IsGenericArchiveProcess(proc)){
        for(auto& c:children){
            if(c.visible&&c.type==L"Edit"&&(c.style&(ES_READONLY|ES_PASSWORD|ES_MULTILINE))==0){
                ReadFilename(c.window,c.text,50);
            }
        }
    }else if(proc==L"winrar.exe"){
        for(const auto& combo:children){
            if(combo.visible&&combo.type==L"ComboBox"&&combo.id==103){
                for(auto& edit:children){
                    if(edit.visible&&edit.parent==combo.window&&edit.type==L"Edit")ReadFilename(edit.window,edit.text,50);
                }
            }
        }
    }
    return pane::folderjump::ResolveDialog(L"#32770",proc,children);
}
bool ViewReady(HWND dialog){
    HWND view=nullptr;
    EnumChildWindows(dialog,[](HWND child,LPARAM data)->BOOL{
        auto type=Class(child);
        if((type!=L"DirectUIHWND"&&type!=L"SysListView32")||!IsWindowVisible(child))return TRUE;
        for(HWND parent=GetParent(child);parent;parent=GetParent(parent)){
            if(Class(parent)==L"SHELLDLL_DefView"){*reinterpret_cast<HWND*>(data)=child;return FALSE;}
        }
        return TRUE;
    },reinterpret_cast<LPARAM>(&view));
    return view!=nullptr;
}
DWORD Integrity(HANDLE process){
    HANDLE token=nullptr;if(!OpenProcessToken(process,TOKEN_QUERY,&token))return MAXDWORD;
    DWORD size=0;GetTokenInformation(token,TokenIntegrityLevel,nullptr,0,&size);std::vector<BYTE> bytes(size);DWORD level=MAXDWORD;
    if(size&&GetTokenInformation(token,TokenIntegrityLevel,bytes.data(),size,&size)){
        auto label=reinterpret_cast<TOKEN_MANDATORY_LABEL*>(bytes.data());auto sid=label->Label.Sid;
        level=*GetSidSubAuthority(sid,*GetSidSubAuthorityCount(sid)-1);
    }CloseHandle(token);return level;
}
bool Accessible(HWND h){
    DWORD pid=0;GetWindowThreadProcessId(h,&pid);HANDLE process=OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,FALSE,pid);if(!process)return false;
    DWORD target=Integrity(process),self=Integrity(GetCurrentProcess());CloseHandle(process);return target!=MAXDWORD&&self!=MAXDWORD&&target<=self;
}
constexpr UINT DialogMessageTimeoutMs=1500;
bool Send(HWND h,UINT message,WPARAM w,LPARAM l,DWORD_PTR& result){return SendMessageTimeoutW(h,message,w,l,SMTO_ABORTIFHUNG|SMTO_BLOCK,DialogMessageTimeoutMs,&result)!=0;}
bool ReadFilename(HWND edit,std::wstring& text,UINT timeout){
    wchar_t buffer[32768]{};DWORD_PTR result=0;
    if(!SendMessageTimeoutW(edit,WM_GETTEXT,32768,reinterpret_cast<LPARAM>(buffer),SMTO_ABORTIFHUNG|SMTO_BLOCK,timeout,&result))return false;
    text=buffer;return true;
}
bool WriteFilename(HWND edit,const wchar_t* text){
    DWORD_PTR result=0;if(!Send(edit,WM_SETTEXT,0,reinterpret_cast<LPARAM>(text),result)||!result)return false;
    // WM_SETTEXT 不会产生组合框的编辑通知；另存为可能仍缓存 SetFileName 的预填值。
    auto combo=GetParent(edit);
    return Class(combo)!=L"ComboBox"||Send(GetParent(combo),WM_COMMAND,MAKEWPARAM(GetDlgCtrlID(combo),CBN_EDITCHANGE),reinterpret_cast<LPARAM>(combo),result);
}
bool WriteArchivePath(HWND edit,const wchar_t* text){
    DWORD_PTR result=0;
    auto combo=GetParent(edit);
    bool inCombo=Class(combo)==L"ComboBox";
    if(inCombo)Send(combo,CB_SETCURSEL,static_cast<WPARAM>(-1),0,result);
    if(!Send(edit,WM_SETTEXT,0,reinterpret_cast<LPARAM>(text),result)||!result)return false;
    auto length=static_cast<LPARAM>(wcslen(text));
    Send(edit,EM_SETSEL,static_cast<WPARAM>(length),length,result);
    if(inCombo)return Send(GetParent(combo),WM_COMMAND,MAKEWPARAM(GetDlgCtrlID(combo),CBN_EDITCHANGE),reinterpret_cast<LPARAM>(combo),result);
    return Send(GetParent(edit),WM_COMMAND,MAKEWPARAM(GetDlgCtrlID(edit),EN_CHANGE),reinterpret_cast<LPARAM>(edit),result);
}
struct InitialFilename {HWND edit=nullptr;std::wstring text;};
struct Navigation {const wchar_t* name;bool confirm;HANDLE cancel;};
#include "FolderTree.h"
bool JumpArchive(HWND dialog,const DialogTarget& target,const wchar_t* path,const Navigation* navigation){
    if(!target||!IsWindowEnabled(dialog)||!IsWindow(target.edit))return false;
    auto cancelled=[&]{return navigation&&WaitForSingleObject(navigation->cancel,0)==WAIT_OBJECT_0;};
    if(cancelled())return false;
    std::wstring nextPath;
    if(target.kind==DialogKind::ArchiveFile){
        std::wstring currentText;
        ReadFilename(target.edit,currentText,DialogMessageTimeoutMs);
        nextPath=CombineArchiveFilePath(path,currentText,navigation?navigation->name:nullptr);
    }else{
        nextPath=FormatArchiveFolderPath(path,target.trailingSlash);
    }
    if(cancelled()||!WriteArchivePath(target.edit,nextPath.c_str()))return false;
    if(target.refreshButton&&IsWindow(target.refreshButton)&&IsWindowVisible(target.refreshButton)){
        PostMessageW(GetParent(target.refreshButton),WM_COMMAND,MAKEWPARAM(GetDlgCtrlID(target.refreshButton),BN_CLICKED),reinterpret_cast<LPARAM>(target.refreshButton));
    }
    SetForegroundWindow(dialog);
    if(navigation&&navigation->confirm){
        return PostMessageW(dialog,WM_COMMAND,MAKEWPARAM(IDOK,BN_CLICKED),reinterpret_cast<LPARAM>(GetDlgItem(dialog,IDOK)))!=FALSE;
    }
    return true;
}
bool FolderPicker(HWND dialog);
// FOS_PICKFOLDERS 的「选择文件夹」可能直接提交。只操作地址栏，即使地址栏不可用也不点确定。
bool BrowseFolder(HWND dialog,const wchar_t* path,const Navigation* navigation){
    auto cancelled=[&]{return navigation&&WaitForSingleObject(navigation->cancel,0)==WAIT_OBJECT_0;};
    HWND band=nullptr;
    EnumChildWindows(dialog,[](HWND window,LPARAM data)->BOOL{
        if(Class(window)!=L"Address Band Root"||!IsWindowVisible(window))return TRUE;
        *reinterpret_cast<HWND*>(data)=window;
        return FALSE;
    },reinterpret_cast<LPARAM>(&band));
    if(!band||cancelled())return false;
    // 激活后才创建或重建的地址编辑框也能找到。只在用户请求跳转期间查找。
    auto address=[&]{
        HWND edit=nullptr;
        EnumChildWindows(band,[](HWND w,LPARAM data)->BOOL{
            if(Class(w)!=L"Edit"||Class(GetParent(w))!=L"ComboBox")return TRUE;
            *reinterpret_cast<HWND*>(data)=w;
            return FALSE;
        },reinterpret_cast<LPARAM>(&edit));
        return edit;
    };
    SetForegroundWindow(dialog);
    HWND edit=address();
    for(int attempt=0;attempt<2&&!IsWindowVisible(edit);++attempt){
        if(cancelled()||!IsChild(dialog,band)||!IsWindowEnabled(dialog))return false;
        if(!PostMessageW(dialog,WM_KEYDOWN,VK_F4,0x003e0001))return false;
        auto deadline=GetTickCount64()+500;
        do{
            Sleep(10);
            if(cancelled()||!IsChild(dialog,band))return false;
            edit=address();
        }while(!IsWindowVisible(edit)&&GetTickCount64()<deadline);
    }
    DWORD_PTR result=0;
    if(cancelled()||!IsChild(dialog,edit)||!IsWindowVisible(edit)||!Send(edit,EM_SETSEL,0,-1,result))return false;
    if(!Send(edit,EM_REPLACESEL,TRUE,reinterpret_cast<LPARAM>(path),result))return false;
    std::wstring written;
    if(!ReadFilename(edit,written)||written!=path||cancelled()||!IsWindowVisible(edit))return false;
    // 让系统选择器在自己的消息循环处理 Enter，避免同步发送绕过键盘预处理。
    if(!PostMessageW(edit,WM_KEYDOWN,VK_RETURN,0x001c0001))return false;
    std::wstring expected=Key(path);
    if(expected.find(L'~')!=std::wstring::npos){
        wchar_t full[32768]{};
        DWORD count=GetLongPathNameW(path,full,32768);
        if(count&&count<32768)expected=Key(full);
    }
    auto deadline=GetTickCount64()+2000;
    while(IsWindow(dialog)&&!cancelled()&&GetTickCount64()<deadline){
        if(!IsChild(dialog,band))return false;
        edit=address();
        if(edit&&!IsWindowVisible(edit)&&ViewReady(dialog)){
            // 地址栏收起也可能是失焦。面包屑显示真实路径时优先核对它，特殊目录用地址框。
            auto parent=FindWindowExW(GetParent(GetParent(GetParent(edit))),nullptr,L"Breadcrumb Parent",nullptr);
            auto toolbar=parent?FindWindowExW(parent,nullptr,L"ToolbarWindow32",nullptr):nullptr;
            std::wstring location;
            if(toolbar&&ReadFilename(toolbar,location)&&location.find(L": ")!=std::wstring::npos)
                location.erase(0,location.find(L": ")+2);
            if((location.empty()||PathIsRelativeW(location.c_str()))&&!ReadFilename(edit,location))return false;
            if(Key(location)==expected&&!cancelled())return true;
        }
        Sleep(20);
    }
    return false;
}
bool Jump(HWND dialog,const wchar_t* path,bool automatic=false,HWND (WINAPI *foreground)()=GetForegroundWindow,const InitialFilename* initial=nullptr,const Navigation* navigation=nullptr){
    if(!path||!PathIsDirectoryW(path)||!Accessible(dialog))return false;
    auto target=ResolveDialog(dialog);if(!target||!IsWindowEnabled(dialog))return false;
    if(target.kind==DialogKind::FolderTree)
        return !automatic&&SelectFolderTree(dialog,target.edit,path,navigation);
    if(target.kind!=DialogKind::FileDialog){
        if(automatic)return false;
        return JumpArchive(dialog,target,path,navigation);
    }
    HWND edit=target.edit;
    DWORD pid=0;DWORD thread=GetWindowThreadProcessId(dialog,&pid);
    DWORD_PTR result=0;if(!Send(edit,WM_GETTEXTLENGTH,0,0,result)||result>32767)return false;
    std::vector<wchar_t> original(result+1);
    if(!Send(edit,WM_GETTEXT,original.size(),reinterpret_cast<LPARAM>(original.data()),result))return false;
    if(automatic&&(!initial||initial->edit!=edit||initial->text!=original.data()))return false;
    // 尾斜杠明确表示目录，避免目标名称被当成文件提交。消息定向发送，不借用剪贴板或全局键盘。
    std::wstring folder(path);if(folder.back()!=L'\\')folder+=L'\\';
    std::wstring latest;
    // 识别线程可以在 50 ms 超时后再探测，跳转线程只有这一次写入前复核。
    // 给正在枚举目录的对话框与其他定向消息相同的响应时间，再检查输入和前台。
    if(automatic&&(!ReadFilename(edit,latest,DialogMessageTimeoutMs)||latest!=initial->text||foreground()!=dialog))return false;
    auto cancelled=[&]{return navigation&&WaitForSingleObject(navigation->cancel,0)==WAIT_OBJECT_0;};
    if(cancelled())return false;
    if(FolderPicker(dialog))return BrowseFolder(dialog,path,navigation);
    bool written=WriteFilename(edit,folder.c_str());
    bool sent=written&&Send(dialog,WM_COMMAND,MAKEWPARAM(IDOK,BN_CLICKED),reinterpret_cast<LPARAM>(GetDlgItem(dialog,IDOK)),result);
    // 系统对话框会把目录导航排入自己的消息队列；等它消费输入后再还原。
    // 仅在本次跳转期间短暂等待，空闲时没有定时器或周期唤醒。
    bool ready=false;
    if(sent){
        auto deadline=GetTickCount64()+2000;
        while(IsWindow(edit)&&GetTickCount64()<deadline){
            wchar_t text[32768]{};
            if(cancelled()||!Send(edit,WM_GETTEXT,32768,reinterpret_cast<LPARAM>(text),result))break;
            if(folder!=text&&(!navigation||ViewReady(dialog))){ready=true;break;}
            Sleep(20);
        }
    }
    DWORD nowPid=0;bool alive=GetWindowThreadProcessId(dialog,&nowPid)==thread&&nowPid==pid&&Filename(dialog)==edit;
    // 自动跳转等待导航期间用户若输入新文字，不再用初始值覆盖。
    if(automatic&&alive){
        wchar_t text[32768]{};
        if(!Send(edit,WM_GETTEXT,32768,reinterpret_cast<LPARAM>(text),result))return false;
        if(text[0]&&folder!=text)return sent;
    }
    bool complete=sent&&ready&&!cancelled();
    bool restored=alive&&WriteFilename(edit,complete&&navigation&&navigation->name?navigation->name:original.data());
    if(sent&&restored&&(!automatic||foreground()==dialog))SetForegroundWindow(dialog);
    if(navigation){
        if(!complete||!restored||cancelled())return false;
        return !navigation->confirm||PostMessageW(dialog,WM_COMMAND,MAKEWPARAM(IDOK,BN_CLICKED),reinterpret_cast<LPARAM>(GetDlgItem(dialog,IDOK)));
    }
    return sent&&restored;
}
using Trigger=void(__stdcall*)(HWND,int,int,int);
// 可选诊断文件由启动环境指定；不记录窗口标题、文件名或目录。
void Diagnostic(const std::wstring& message){
    auto line=L"Pane.FolderJump "+message+L"\r\n";OutputDebugStringW(line.c_str());
    wchar_t path[32768]{};DWORD size=GetEnvironmentVariableW(L"PANE_FOLDER_JUMP_LOG",path,32768);
    if(!size||size>=32768)return;
    HANDLE file=CreateFileW(path,FILE_APPEND_DATA,FILE_SHARE_READ|FILE_SHARE_WRITE,nullptr,OPEN_ALWAYS,FILE_ATTRIBUTE_NORMAL,nullptr);
    if(file==INVALID_HANDLE_VALUE)return;
    // 诊断字段均为 ASCII，文件可直接用文本编辑器查看。
    std::string bytes;for(auto c:line)bytes+=static_cast<char>(c);
    DWORD written=0;WriteFile(file,bytes.data(),static_cast<DWORD>(bytes.size()),&written,nullptr);CloseHandle(file);
}
struct KeyBinding {
    UINT modifiers=MOD_CONTROL,key='G';
    bool operator==(const KeyBinding& other)const{return modifiers==other.modifiers&&key==other.key;}
};
bool RegisterKey(int id,KeyBinding key={}){
    if(!key.key)return false;
    if(RegisterHotKey(nullptr,id,key.modifiers|MOD_NOREPEAT,key.key))return true;
    DWORD error=GetLastError();std::wstring name;
    if(key.modifiers&MOD_CONTROL)name+=L"Ctrl+";if(key.modifiers&MOD_ALT)name+=L"Alt+";
    if(key.modifiers&MOD_SHIFT)name+=L"Shift+";if(key.modifiers&MOD_WIN)name+=L"Win+";
    if(key.key>='A'&&key.key<='Z')name+=static_cast<wchar_t>(key.key);else name+=L"VK"+std::to_wstring(key.key);
    Diagnostic(L"RegisterHotKey failed key="+name+L" error="+std::to_wstring(error));return false;
}
using DialogCallback=void(__stdcall*)(HWND,RECT,int,const wchar_t*,const wchar_t*);
struct Configuration {bool enabled=true,automatic=false;KeyBinding jump{},menu{MOD_CONTROL|MOD_SHIFT,'G'};DialogCallback dialogChanged=nullptr;bool filter=false;};
struct ApplyRequest {Configuration config;HANDLE done;};
struct DiagnosticRequest { HANDLE done; int bits=0; };
struct Service;
thread_local Service* current=nullptr;
#include "DialogTracker.h"
bool FolderPicker(HWND dialog){return DialogTracker::IsFolderPicker(dialog);}
struct Service {
    DialogTracker tracker;
    Trigger trigger;std::thread worker;DWORD thread=0;HANDLE ready=CreateEventW(nullptr,TRUE,FALSE,nullptr);HWINEVENTHOOK hook=nullptr,destroyHook=nullptr;
    Hotkeys keys;std::mutex mutex;std::map<HWND,unsigned long long> activated;unsigned long long sequence=0;
    std::function<bool(int,KeyBinding)> registerKey=RegisterKey;
    std::function<void(int)> unregisterKey=[](int id){UnregisterHotKey(nullptr,id);};
    Configuration config;std::set<HWND> seen;HWND pending=nullptr;ULONGLONG deadline=0,started=0;UINT_PTR timer=0;int problem=0;
    HWND observedForeground=nullptr;bool pendingAutomatic=false,waitingRecognition=false;
    HWINEVENTHOOK showHook=nullptr,startHook=nullptr;
    UINT_PTR activationTimer=0;
    HWND opening=nullptr;
    ULONGLONG activationDeadline=0;
    void CancelActivation(){
        if(activationTimer)KillTimer(nullptr,activationTimer);
        activationTimer=0;opening=nullptr;
    }
    void DialogOpening(HWND window){
        // “打开方式”切换宿主时，窗口显示和前台切换可能先于实际激活。
        if(!config.enabled||!window||GetAncestor(window,GA_ROOT)!=window||Class(window)!=L"#32770")return;
        opening=window;activationDeadline=GetTickCount64()+1500;
        if(!activationTimer)activationTimer=SetTimer(nullptr,0,80,nullptr);
        if(!activationTimer)opening=nullptr;
    }
    void CheckActivation(){
        if(!opening)return;
        if(!IsWindow(opening)||GetTickCount64()>=activationDeadline){CancelActivation();return;}
        if(foreground()!=opening||!IsWindowVisible(opening))return;
        auto window=opening;CancelActivation();
        Foreground(window);
    }
    // 异步跳转线程只读取快照；销毁通知和首次捕获由事件线程维护。
    std::map<HWND,InitialFilename> initialFilenames;
    // 隐藏桌面夹具可替换查询；生产始终重新读取真实前台。
    HWND (WINAPI *foreground)()=GetForegroundWindow;
    explicit Service(Trigger cb):trigger(cb){}
    void Problem(int value){if(problem!=value){problem=value;trigger(nullptr,10,value,0);}}
    void CancelPending(){if(timer)KillTimer(nullptr,timer);timer=0;pending=nullptr;}
    bool AutomaticTo(HWND window,const wchar_t* path){
        InitialFilename initial;
        {std::lock_guard<std::mutex> lock(mutex);auto i=initialFilenames.find(window);if(i==initialFilenames.end())return false;initial=i->second;}
        return foreground()==window&&Jump(window,path,true,foreground,&initial);
    }
    void Register(HWND dialog){
        if(keys.dialog==dialog)return;int failed=0;
        keys.Change(dialog,[&](int id){
            if(id==2&&config.jump==config.menu)return false;
            auto key=id==1?config.jump:config.menu;
            if(!key.key)return false;
            bool ok=registerKey(id,key);if(!ok)failed|=id;return ok;
        },unregisterKey);
        if(dialog)Problem(failed);
    }
    void TryPending(){
        if(!pending)return;HWND window=pending;
        if(!config.enabled||foreground()!=window||!IsWindow(window)){CancelPending();return;}
        if(GetTickCount64()>=deadline){if(pendingAutomatic)Diagnostic(L"automatic readiness timeout");CancelPending();return;}
        auto target=ResolveDialog(window);if(!target)return;
        if(waitingRecognition){
            Diagnostic(L"delayed recognition succeeded elapsedMs="+std::to_wstring(GetTickCount64()-started));
            waitingRecognition=false;
        }
        Register(window);
        tracker.Track(config,window,foreground(),target.kind);
        if(target.kind!=DialogKind::FileDialog||!pendingAutomatic||!config.automatic){CancelPending();return;}
        std::wstring text;if(!ReadFilename(target.edit,text))return;
        {std::lock_guard<std::mutex> lock(mutex);initialFilenames.emplace(window,InitialFilename{target.edit,text});}
        // Shell 初次显示时可能在同一帧替换文件名控件和列表。仅自动跳转等初始化稳定，
        // 先前记录的初值仍由 Jump 复核，不覆盖等待期间的手工输入。
        if(GetTickCount64()-started<100||!ViewReady(window)||!IsWindowEnabled(window))return;
        CancelPending();
        trigger(window,3,0,0);
    }
    void Foreground(HWND notified){
        if(!config.enabled)return;auto window=foreground();auto name=Class(window);
        if(notified!=window)DialogOpening(notified);
        bool entered=observedForeground!=window;observedForeground=window;
        if(pending&&pending!=window)CancelPending();
        if(name==L"CabinetWClass"||name==L"ExploreWClass"||name==L"ArkeWindow"){
            std::lock_guard<std::mutex> lock(mutex);
            for(auto i=activated.begin();i!=activated.end();)if(!IsWindow(i->first))i=activated.erase(i);else ++i;
            activated[window]=++sequence;
        }
        auto target=ResolveDialog(window);
        auto dialog=target?window:nullptr;
        if(dialog!=keys.dialog||(!dialog&&name==L"#32770"))Diagnostic(dialog?L"foreground recognized=1":L"foreground recognized=0");
        Register(dialog);
        tracker.Track(config,dialog,window,target.kind);
        bool automatic=config.automatic&&name==L"#32770"&&(!target||target.kind==DialogKind::FileDialog)&&seen.insert(window).second;
        // 设置变化沿用当前识别窗口期，不增加第二个计时器或延长截止时间。
        if(pending&&automatic)pendingAutomatic=true;
        if(!pending&&name==L"#32770"&&((!dialog&&entered)||automatic)){
            pending=window;started=GetTickCount64();deadline=started+2000;
            pendingAutomatic=automatic;waitingRecognition=!dialog;
            TryPending();
            if(pending){timer=SetTimer(nullptr,0,40,nullptr);if(!timer)CancelPending();}
        }
    }
    void Destroyed(HWND window){if(window&&window==opening)CancelActivation();if(window&&window==tracker.dialog)tracker.Stop(true);seen.erase(window);{std::lock_guard<std::mutex> lock(mutex);initialFilenames.erase(window);activated.erase(window);}if(pending==window)CancelPending();if(keys.dialog==window)Register(nullptr);if(observedForeground==window)observedForeground=nullptr;}
    void Apply(Configuration next){
        if(!next.enabled||!next.dialogChanged)tracker.Stop(false);
        tracker.Configure(next);
        bool changed=!(config.jump==next.jump)||!(config.menu==next.menu);
        if(changed||!next.enabled)Register(nullptr);
        if(changed||!next.enabled)Problem(0);config=next;
        if(!config.enabled){
            CancelActivation();DialogTracker::Release(showHook);DialogTracker::Release(startHook);
            CancelPending();observedForeground=nullptr;if(hook)UnhookWinEvent(hook);hook=nullptr;
            if(destroyHook)UnhookWinEvent(destroyHook);destroyHook=nullptr;return;
        }
        for(auto i=seen.begin();i!=seen.end();)if(!IsWindow(*i))i=seen.erase(i);else ++i;
        {std::lock_guard<std::mutex> lock(mutex);for(auto i=initialFilenames.begin();i!=initialFilenames.end();)if(!IsWindow(i->first))i=initialFilenames.erase(i);else ++i;}
        if(!config.automatic)pendingAutomatic=false;
        auto opened=+[](HWINEVENTHOOK,DWORD event,HWND window,LONG object,LONG child,DWORD,DWORD){
            if(current&&(event==EVENT_SYSTEM_DIALOGSTART||(object==OBJID_WINDOW&&child==CHILDID_SELF)))
                current->DialogOpening(window);
        };
        if(!showHook)showHook=SetWinEventHook(EVENT_OBJECT_SHOW,EVENT_OBJECT_SHOW,nullptr,opened,0,0,WINEVENT_OUTOFCONTEXT);
        if(!startHook)startHook=SetWinEventHook(EVENT_SYSTEM_DIALOGSTART,EVENT_SYSTEM_DIALOGSTART,nullptr,opened,0,0,WINEVENT_OUTOFCONTEXT);
        if(!hook)hook=SetWinEventHook(EVENT_SYSTEM_FOREGROUND,EVENT_SYSTEM_FOREGROUND,nullptr,[](HWINEVENTHOOK,DWORD,HWND window,LONG,LONG,DWORD,DWORD){if(current)current->Foreground(window);},0,0,WINEVENT_OUTOFCONTEXT);
        if(!destroyHook)destroyHook=SetWinEventHook(EVENT_OBJECT_DESTROY,EVENT_OBJECT_DESTROY,nullptr,[](HWINEVENTHOOK,DWORD,HWND window,LONG object,LONG child,DWORD,DWORD){if(current&&object==OBJID_WINDOW&&child==CHILDID_SELF)current->Destroyed(window);},0,0,WINEVENT_OUTOFCONTEXT);
        Foreground(foreground());
    }
    void Run(){
        current=this;thread=GetCurrentThreadId();MSG msg{};PeekMessageW(&msg,nullptr,WM_USER,WM_USER,PM_NOREMOVE);
        std::vector<HWND> existing;
        EnumWindows([](HWND window,LPARAM data)->BOOL{auto type=Class(window);if(type==L"CabinetWClass"||type==L"ExploreWClass"||type==L"ArkeWindow")reinterpret_cast<std::vector<HWND>*>(data)->push_back(window);return TRUE;},reinterpret_cast<LPARAM>(&existing));
        for(auto i=existing.rbegin();i!=existing.rend();++i)activated[*i]=++sequence;
        Apply(config);SetEvent(ready);
        while(GetMessageW(&msg,nullptr,0,0)>0){
            if(msg.message==WM_APP+46){auto request=reinterpret_cast<ApplyRequest*>(msg.lParam);Apply(request->config);SetEvent(request->done);}
            else if(msg.message==WM_APP+55){auto r=reinterpret_cast<DiagnosticRequest*>(msg.lParam);r->bits=(hook?1:0)|(destroyHook?2:0)|(timer?4:0)|(keys.direct?8:0)|(keys.menu?16:0);SetEvent(r->done);}
            else if(msg.message==WM_TIMER&&timer&&msg.wParam==timer)TryPending();
            else if(msg.message==WM_TIMER&&activationTimer&&msg.wParam==activationTimer)CheckActivation();
            else if(msg.message==WM_TIMER&&tracker.timer&&msg.wParam==tracker.timer)tracker.Flush(foreground());
            else if(msg.message==WM_TIMER&&tracker.typeTimer&&msg.wParam==tracker.typeTimer)tracker.CheckType(foreground());
            else if(msg.message==WM_HOTKEY&&config.enabled&&keys.dialog&&foreground()==keys.dialog){
                auto target=ResolveDialog(keys.dialog);RECT r{};
                HWND anchor=(target.edit&&IsWindowVisible(target.edit))?target.edit:keys.dialog;
                if(target&&GetWindowRect(anchor,&r))trigger(keys.dialog,static_cast<int>(msg.wParam),r.left,r.bottom);
            }else{TranslateMessage(&msg);DispatchMessageW(&msg);}
        }
        auto disabled=config;disabled.enabled=false;Apply(disabled);current=nullptr;
    }
    ~Service(){if(worker.joinable()){PostThreadMessageW(thread,WM_QUIT,0,0);worker.join();}CloseHandle(ready);}
};
std::wstring Display(const std::wstring& path){
    ComPtr<IShellItem> item;PWSTR text=nullptr;
    if(SUCCEEDED(SHCreateItemFromParsingName(path.c_str(),nullptr,IID_PPV_ARGS(&item)))&&SUCCEEDED(item->GetDisplayName(SIGDN_NORMALDISPLAY,&text))){std::wstring result(text);CoTaskMemFree(text);return result;}
    return PathFindFileNameW(path.c_str());
}
std::vector<Entry> Entries(Service* service,bool showRecent=true,int recentLimit=8){
    Apartment apartment;std::vector<Entry> entries;std::map<HWND,unsigned long long> activated;
    if(service){std::lock_guard<std::mutex> lock(service->mutex);activated=service->activated;}
    ComPtr<IShellWindows> windows;
    if(SUCCEEDED(CoCreateInstance(CLSID_ShellWindows,nullptr,CLSCTX_ALL,IID_PPV_ARGS(&windows)))){
        long count=0;windows->get_Count(&count);
        for(long i=0;i<count;i++){
            VARIANT index{};index.vt=VT_I4;index.lVal=i;ComPtr<IDispatch> dispatch;ComPtr<IWebBrowser2> browser;
            if(FAILED(windows->Item(index,&dispatch))||!dispatch||FAILED(dispatch.As(&browser)))continue;
            SHANDLE_PTR handle=0;browser->get_HWND(&handle);auto window=reinterpret_cast<HWND>(handle);auto type=Class(window);
            if(type!=L"CabinetWClass"&&type!=L"ExploreWClass")continue;
            BSTR url=nullptr;if(SUCCEEDED(browser->get_LocationURL(&url))&&url){
                wchar_t path[32768]{};DWORD size=32768;
                if(SUCCEEDED(PathCreateFromUrlW(url,path,&size,0)))entries.push_back({window,path,L"",false,activated[window]});
                SysFreeString(url);
            }
        }
    }
    PWSTR recent=nullptr;
    if(showRecent&&SUCCEEDED(SHGetKnownFolderPath(FOLDERID_Recent,KF_FLAG_DEFAULT,nullptr,&recent))){
        std::wstring root(recent);CoTaskMemFree(recent);WIN32_FIND_DATAW data{};
        HANDLE find=FindFirstFileW((root+L"\\*.lnk").c_str(),&data);
        if(find!=INVALID_HANDLE_VALUE){do{
            if(data.dwFileAttributes&FILE_ATTRIBUTE_DIRECTORY)continue;
            ComPtr<IShellLinkW> link;ComPtr<IPersistFile> file;
            if(FAILED(CoCreateInstance(CLSID_ShellLink,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&link)))||FAILED(link.As(&file))||FAILED(file->Load((root+L"\\"+data.cFileName).c_str(),STGM_READ)))continue;
            // 不 Resolve：不搜索失效目标，不弹 Shell 提示。
            wchar_t path[32768]{};if(SUCCEEDED(link->GetPath(path,32768,nullptr,SLGP_RAWPATH)))entries.push_back({nullptr,path,L"",true,(static_cast<unsigned long long>(data.ftLastWriteTime.dwHighDateTime)<<32)|data.ftLastWriteTime.dwLowDateTime});
        }while(FindNextFileW(find,&data));FindClose(find);}
    }
    auto result=Select(std::move(entries),[](const std::wstring& path){return PathIsDirectoryW(path.c_str())!=FALSE;},showRecent,recentLimit);
    int recentNames = 0;
    for (auto& e : result) {
        if (!e.recent || ++recentNames <= 8) {
            e.name = Display(e.path);
            continue;
        }
        // 仅供跨组去重后补位的候选不再访问目录（可能在慢速网络盘）。
        SHFILEINFOW info{};
        if (SHGetFileInfoW(e.path.c_str(), FILE_ATTRIBUTE_DIRECTORY, &info, sizeof(info), SHGFI_USEFILEATTRIBUTES | SHGFI_DISPLAYNAME))
            e.name = info.szDisplayName;
        if (e.name.empty()) e.name = PathFindFileNameW(e.path.c_str());
        if (e.name.empty()) e.name = e.path;
    }
    return result;
}
}
API void* PaneFolderJumpStart(Trigger trigger){
    try{auto service=std::make_unique<Service>(trigger);service->worker=std::thread([s=service.get()]{s->Run();});WaitForSingleObject(service->ready,INFINITE);if(!service->hook)return nullptr;return service.release();}catch(...){return nullptr;}
}
API void PaneFolderJumpStop(void* value){delete static_cast<Service*>(value);}
using EntryCallback=void(__stdcall*)(const wchar_t*,const wchar_t*,int);
API void PaneFolderJumpEntries(void* value,EntryCallback callback){try{for(const auto& e:Entries(static_cast<Service*>(value)))callback(e.path.c_str(),e.name.c_str(),e.recent?1:0);}catch(...){}}
API void PaneReadDialog(HWND window,int filter,DialogCallback callback){
    try{
        auto target=ResolveDialog(window);
        if(!window||!callback||!target)return;
        DialogTracker snapshot;
        snapshot.Describe(window,target.kind);snapshot.callback=callback;
        if(filter&&target.kind==DialogKind::FileDialog&&!snapshot.foldersOnly)snapshot.ReadType();
        snapshot.Flush(window);
    }catch(...){ /* 外部窗口消失或无法读取时沿用原选区流程。 */ }
}
// 对话框正停在哪个文件夹：只读地址栏的文字，每条消息最多等 50 ms，不监听、不改对话框。
API int PaneDialogFolder(HWND dialog,wchar_t* output,int capacity){
    try{
        if(!output||capacity<=0||!Filename(dialog))return 0;
        HWND bar=nullptr;
        EnumChildWindows(dialog,[](HWND child,LPARAM data)->BOOL{
            if(Class(child)!=L"ToolbarWindow32"||Class(GetParent(child))!=L"Breadcrumb Parent")return TRUE;
            *reinterpret_cast<HWND*>(data)=child;return FALSE;
        },reinterpret_cast<LPARAM>(&bar));
        std::wstring text;if(!bar||!ReadFilename(bar,text))return 0;
        auto address=ParseAddress(text);
        if(address.path.empty()&&!address.name.empty()){
            Apartment apartment;
            for(auto id:{FOLDERID_Downloads,FOLDERID_Desktop,FOLDERID_Documents,FOLDERID_Pictures,FOLDERID_Videos,FOLDERID_Music}){
                PWSTR known=nullptr;if(FAILED(SHGetKnownFolderPath(id,KF_FLAG_DONT_VERIFY,nullptr,&known)))continue;
                std::wstring path(known);CoTaskMemFree(known);
                if(Display(path)==address.name){address.path=path;break;}
            }
        }
        if(address.path.empty()||address.path.size()>=static_cast<size_t>(capacity))return 0;
        wcscpy_s(output,capacity,address.path.c_str());return 1;
    }catch(...){return 0;}
}
API int PaneFolderJumpTo(HWND dialog,const wchar_t* path){try{return Jump(dialog,path)?1:0;}catch(...){return 0;}}
API int PaneDialogNavigate(HWND dialog,const wchar_t* path,const wchar_t* name,int confirm,HANDLE cancel){
    Navigation navigation{name,confirm!=0,cancel};
    try{return Jump(dialog,path,false,GetForegroundWindow,nullptr,&navigation)?1:0;}catch(...){return 0;}
}

API void PaneFolderJumpApplySearch(void* value,int enabled,UINT jumpMods,UINT jumpKey,UINT menuMods,UINT menuKey,int automatic,DialogCallback callback,int filter){
    auto service=static_cast<Service*>(value);if(!service)return;
    ApplyRequest request{{enabled!=0,automatic!=0,{jumpMods,jumpKey},{menuMods,menuKey},callback,filter!=0},CreateEventW(nullptr,TRUE,FALSE,nullptr)};
    if(request.done&&PostThreadMessageW(service->thread,WM_APP+46,0,reinterpret_cast<LPARAM>(&request)))WaitForSingleObject(request.done,INFINITE);
    if(request.done)CloseHandle(request.done);
}
API void PaneFolderJumpApply(void* value,int enabled,UINT jumpMods,UINT jumpKey,UINT menuMods,UINT menuKey,int automatic){
    PaneFolderJumpApplySearch(value,enabled,jumpMods,jumpKey,menuMods,menuKey,automatic,nullptr,0);
}
API void PaneFolderJumpEntriesFiltered(void* value,EntryCallback callback,int recent){try{for(const auto& e:Entries(static_cast<Service*>(value),recent!=0))callback(e.path.c_str(),e.name.c_str(),e.recent?1:0);}catch(...){}}
// 原生候选预留最多 8 个最近项，供合并 Arke 后补足；两个序号都没有才比较 Z 序。
API void PaneFolderJumpCandidates(void* value, EntryCallback callback, int recent, int recentLimit,
    HWND* explorer, unsigned long long* explorerOrder) {
    *explorer = nullptr;
    *explorerOrder = 0;
    try {
        auto service = static_cast<Service*>(value);
        auto entries = Entries(service, recent != 0, recentLimit);
        for (const auto& e : entries) callback(e.path.c_str(), e.name.c_str(), e.recent ? 1 : 0);
        if (!entries.empty() && !entries.front().recent) {
            *explorer = entries.front().window;
            *explorerOrder = entries.front().order;
        }
    } catch (...) {}
}

API void PaneFolderJumpArkeOrder(void* value, HWND explorer, unsigned long long explorerOrder, HWND arke,
    unsigned long long* arkeOrder, int* arkeAbove) {
    *arkeOrder = 0;
    *arkeAbove = 0;
    try {
        if (!arke || !explorer) return;
        auto service = static_cast<Service*>(value);
        if (service) {
            std::lock_guard<std::mutex> lock(service->mutex);
            auto it = service->activated.find(arke);
            if (it != service->activated.end()) *arkeOrder = it->second;
        }
        if (*arkeOrder || explorerOrder) return;
        struct Positions { HWND explorer, arke; bool sawExplorer, sawArke, arkeFirst; };
        Positions order{explorer, arke, false, false, false};
        EnumWindows([](HWND hwnd, LPARAM param)->BOOL {
            auto& p = *reinterpret_cast<Positions*>(param);
            if (hwnd == p.arke) { p.sawArke = true; p.arkeFirst = !p.sawExplorer; }
            if (hwnd == p.explorer) p.sawExplorer = true;
            return !(p.sawExplorer && p.sawArke);
        }, reinterpret_cast<LPARAM>(&order));
        *arkeAbove = order.sawExplorer && order.sawArke && order.arkeFirst;
    } catch (...) {}
}
API int PaneFolderJumpAutoTo(void* value,HWND dialog,const wchar_t* path){try{return value&&static_cast<Service*>(value)->AutomaticTo(dialog,path)?1:0;}catch(...){return 0;}}

// 只在服务线程读取真实句柄和注册状态；调用方负责与停止串行。
API int PaneFolderJumpDiagnostics(void* value){
    auto service=static_cast<Service*>(value);if(!service)return 0;
    DiagnosticRequest request{CreateEventW(nullptr,TRUE,FALSE,nullptr)};
    if(request.done&&PostThreadMessageW(service->thread,WM_APP+55,0,reinterpret_cast<LPARAM>(&request)))WaitForSingleObject(request.done,INFINITE);
    if(request.done)CloseHandle(request.done);return request.bits;
}
