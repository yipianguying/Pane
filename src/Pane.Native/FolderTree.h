#pragma once
// 树形浏览器不提供地址栏。跨进程只用无指针的树消息和系统辅助功能接口，
// 按「此电脑 → 盘符 → 各级目录」定位。最终只改变选中项，不替用户提交。
bool SelectFolderTree(HWND dialog,HWND tree,const wchar_t* path,const Navigation* navigation){
    std::wstring full=FormatArchiveFolderPath(path,false);
    if(full.size()<3||full[1]!=L':'||full[2]!=L'\\')return false;
    auto deadline=GetTickCount64()+5000;
    auto active=[&]{
        return GetTickCount64()<deadline&&IsChild(dialog,tree)&&IsWindowEnabled(dialog)&&
            (!navigation||WaitForSingleObject(navigation->cancel,0)!=WAIT_OBJECT_0);
    };
    if(!active())return false;
    Apartment apartment;
    ComPtr<IAccessible> accessible;
    if(FAILED(AccessibleObjectFromWindow(tree,static_cast<DWORD>(OBJID_CLIENT),IID_PPV_ARGS(&accessible))))return false;
    auto send=[&](UINT msg,WPARAM w,DWORD_PTR item)->DWORD_PTR{
        DWORD_PTR result=0;
        return active()&&Send(tree,msg,w,static_cast<LPARAM>(item),result)?result:0;
    };
    auto label=[&](DWORD_PTR item){
        VARIANT child{};child.vt=VT_I4;
        child.lVal=static_cast<LONG>(send(TVM_MAPHTREEITEMTOACCID,static_cast<WPARAM>(item),0));
        BSTR text=nullptr;
        if(child.lVal)accessible->get_accName(child,&text);
        std::wstring result=text?text:L"";
        SysFreeString(text);
        return result;
    };
    auto find=[&](DWORD_PTR parent,const std::wstring& name,const std::wstring& alternate=L"")->DWORD_PTR{
        if(!parent)return 0;
        send(TVM_EXPAND,TVE_EXPAND,parent);
        auto until=GetTickCount64()+750;
        DWORD_PTR item;
        while(!(item=send(TVM_GETNEXTITEM,TVGN_CHILD,parent))&&active()&&GetTickCount64()<until)Sleep(15);
        for(;item&&active();item=send(TVM_GETNEXTITEM,TVGN_NEXT,item)){
            auto text=label(item);
            if(!text.empty()&&(!_wcsicmp(text.c_str(),name.c_str())||!_wcsicmp(text.c_str(),alternate.c_str())))return item;
        }
        return 0;
    };
    auto display=[](const wchar_t* folder){
        SHFILEINFOW info{};
        SHGetFileInfoW(folder,0,&info,sizeof(info),SHGFI_DISPLAYNAME);
        return std::wstring(info.szDisplayName);
    };
    PIDLIST_ABSOLUTE computer=nullptr;
    if(FAILED(SHGetKnownFolderIDList(FOLDERID_ComputerFolder,0,nullptr,&computer)))return false;
    SHFILEINFOW info{};
    SHGetFileInfoW(reinterpret_cast<LPCWSTR>(computer),0,&info,sizeof(info),SHGFI_PIDL|SHGFI_DISPLAYNAME);
    CoTaskMemFree(computer);
    auto desktop=send(TVM_GETNEXTITEM,TVGN_ROOT,0);
    auto drives=find(desktop,info.szDisplayName);
    auto item=find(drives,display(full.substr(0,3).c_str()));
    for(size_t start=3;item&&start<full.size();){
        auto end=full.find(L'\\',start);
        item=find(item,full.substr(start,end-start),display(full.substr(0,end).c_str()));
        if(end==std::wstring::npos)break;
        start=end+1;
    }
    if(!item||!active())return false;
    // 路径不可见、窗口已关闭或用户取消时，不能点到上一次的选中项。
    send(TVM_SELECTITEM,TVGN_CARET,item);
    if(send(TVM_GETNEXTITEM,TVGN_CARET,0)!=item)return false;
    send(TVM_ENSUREVISIBLE,0,item);
    if(!active())return false;
    SetForegroundWindow(dialog);
    return true;
}
