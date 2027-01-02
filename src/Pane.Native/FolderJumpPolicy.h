#pragma once
#include <windows.h>
#include <string>
#include <vector>
#include <algorithm>

namespace pane::folderjump {
struct Control {
    HWND window;
    HWND parent;
    std::wstring type;
    int id;
    bool visible = true;
    DWORD style = 0;
    std::wstring text = {};
};

enum class DialogKind {
    None = 0,
    FileDialog,
    ArchiveFolder,
    ArchiveFile,
    FolderTree,
};

struct DialogTarget {
    DialogKind kind = DialogKind::None;
    HWND edit = nullptr;
    HWND refreshButton = nullptr;
    bool trailingSlash = false;
    explicit operator bool() const { return kind != DialogKind::None && edit != nullptr; }
};

inline std::wstring ToLowerAscii(std::wstring text) {
    for (auto& ch : text) {
        if (ch >= L'A' && ch <= L'Z') ch = static_cast<wchar_t>(ch - L'A' + L'a');
    }
    return text;
}

inline std::wstring TrimPathText(std::wstring text) {
    auto isSpace = [](wchar_t ch) { return ch == L' ' || ch == L'\t' || ch == L'\r' || ch == L'\n'; };
    while (!text.empty() && isSpace(text.front())) text.erase(text.begin());
    while (!text.empty() && isSpace(text.back())) text.pop_back();
    if (text.size() >= 2 && text.front() == L'"' && text.back() == L'"') {
        text = text.substr(1, text.size() - 2);
        while (!text.empty() && isSpace(text.front())) text.erase(text.begin());
        while (!text.empty() && isSpace(text.back())) text.pop_back();
    }
    return text;
}

inline bool IsDriveOrUncPath(const std::wstring& raw) {
    auto text = TrimPathText(raw);
    if (text.size() >= 3 && ((text[0] >= L'A' && text[0] <= L'Z') || (text[0] >= L'a' && text[0] <= L'z')) &&
        text[1] == L':' && (text[2] == L'\\' || text[2] == L'/')) return true;
    return text.size() >= 3 && text[0] == L'\\' && text[1] == L'\\' && text[2] != L'\\';
}

inline bool LooksLikeArchiveFile(const std::wstring& raw) {
    auto text = TrimPathText(raw);
    if (text.empty() || text.back() == L'\\' || text.back() == L'/') return false;
    auto slash = text.find_last_of(L"\\/");
    auto leaf = slash == std::wstring::npos ? text : text.substr(slash + 1);
    auto dot = leaf.rfind(L'.');
    if (dot == std::wstring::npos || dot + 1 >= leaf.size()) return false;
    auto ext = ToLowerAscii(leaf.substr(dot));
    static constexpr const wchar_t* ArchiveExts[] = {
        L".rar", L".zip", L".7z", L".tar", L".gz", L".tgz", L".xz", L".bz2", L".zst",
        L".cab", L".iso", L".wim", L".exe", L".lzh", L".zipx", L".egg", L".alz", L".arj"
    };
    for (const auto* candidate : ArchiveExts) {
        if (ext == candidate) return true;
    }
    return false;
}

inline bool IsGenericArchiveProcess(const std::wstring& processLower) {
    static constexpr const wchar_t* GenericProcesses[] = {
        L"bandizip.exe", L"bandizip32.exe", L"bandizip64.exe",
        L"360zip.exe", L"haozip.exe", L"kuaizip.exe",
        L"winzip32.exe", L"winzip64.exe", L"peazip.exe"
    };
    for (const auto* name : GenericProcesses) {
        if (processLower == name) return true;
    }
    return false;
}

inline bool IsKnownArchiveProcess(const std::wstring& processLower) {
    return processLower == L"winrar.exe" ||
        processLower == L"7zg.exe" || processLower == L"7zfm.exe" ||
        processLower == L"nanazipg.exe" || processLower == L"nanazip.exe" || processLower == L"nanazip.modern.exe" ||
        processLower == L"explorer.exe" ||
        IsGenericArchiveProcess(processLower);
}

inline std::wstring FormatArchiveFolderPath(const std::wstring& folder, bool trailingSlash) {
    std::wstring result = TrimPathText(folder);
    std::replace(result.begin(), result.end(), L'/', L'\\');
    while (result.size() > 3 && result.back() == L'\\') result.pop_back();
    if (result.size() == 2 && result[1] == L':') result += L'\\';
    if (trailingSlash && !result.empty() && result.back() != L'\\') result += L'\\';
    return result;
}

inline std::wstring CombineArchiveFilePath(const std::wstring& folder, const std::wstring& currentText, const wchar_t* explicitName = nullptr) {
    std::wstring base = FormatArchiveFolderPath(folder, true);
    if (explicitName && *explicitName) return base + explicitName;
    auto trimmed = TrimPathText(currentText);
    if (trimmed.empty() || trimmed.back() == L'\\' || trimmed.back() == L'/') return base;
    auto slash = trimmed.find_last_of(L"\\/");
    auto leaf = slash == std::wstring::npos ? trimmed : trimmed.substr(slash + 1);
    if (leaf.empty() || leaf == L"." || leaf == L"..") return base;
    return base + leaf;
}

inline HWND Filename(const std::wstring& type, const std::vector<Control>& controls) {
    if(type!=L"#32770")return nullptr;
    bool shell=false,accept=false;
    for(const auto& c:controls){
        shell|=c.visible&&c.type==L"SHELLDLL_DefView";
        accept|=c.visible&&c.type==L"Button"&&c.id==IDOK;
    }
    if(!shell||!accept)return nullptr;
    for(const auto& c:controls)if(c.visible&&c.type==L"Edit"&&c.id==0x480)return c.window;
    for(const auto& c:controls)if(c.visible&&c.type==L"Edit")
        for(const auto& p:controls)if(p.visible&&p.window==c.parent&&p.type==L"ComboBox"&&p.id==0x47c)return c.window;
    // 另存为的文件类型框没有 Edit；地址栏使用自己的非零 ID。
    // 只接受 FloatNotifySink 下唯一的可见文件名候选，歧义时不接管。
    HWND candidate=nullptr;
    for(const auto& c:controls)if(c.visible&&c.type==L"Edit"&&c.id==1001)
        for(const auto& p:controls)if(p.visible&&p.window==c.parent&&p.type==L"ComboBox"&&p.id==0)
            for(const auto& sink:controls)if(sink.visible&&sink.window==p.parent&&sink.type==L"FloatNotifySink"){
                if(candidate)return nullptr;
                candidate=c.window;
            }
    return candidate;
}

inline DialogTarget ResolveDialog(const std::wstring& type, const std::wstring& processName, const std::vector<Control>& controls) {
    if (HWND edit = Filename(type, controls)) return { DialogKind::FileDialog, edit, nullptr, false };
    if (type != L"#32770") return {};
    auto proc = ToLowerAscii(processName);

    auto findCtrl = [&](const wchar_t* ctrlType, int id, bool requireVisible, HWND parentFilter = nullptr, bool matchParent = false) -> const Control* {
        for (const auto& c : controls) {
            if (requireVisible && !c.visible) continue;
            if (matchParent && c.parent != parentFilter) continue;
            if (c.id == id && c.type == ctrlType) return &c;
        }
        return nullptr;
    };
    auto comboEdit = [&](HWND combo, bool requireVisible) -> const Control* {
        for (const auto& c : controls) {
            if (c.parent == combo && c.type == L"Edit" && (!requireVisible || c.visible)) return &c;
        }
        return nullptr;
    };

    bool hasOk = findCtrl(L"Button", IDOK, true) != nullptr;
    bool hasCancel = findCtrl(L"Button", IDCANCEL, true) != nullptr;
    bool hasTab = findCtrl(L"SysTabControl32", 12320, true) != nullptr;

    // Nimbeam 的「添加项目」使用新版外观的 SHBrowseForFolder，没有文件名框。
    // 要求系统命名空间控件和它自己的树同时可见，不能仅凭标题或普通树控件判断。
    if (hasOk && hasCancel && findCtrl(L"Static", 14146, true)) {
        if (auto shell = findCtrl(L"SHBrowseForFolder ShellNameSpace Control", 0, true)) {
            if (auto tree = findCtrl(L"SysTreeView32", 100, true, shell->window, true)) {
                if (!findCtrl(L"Edit", 14148, true))
                    return { DialogKind::FolderTree, tree->window };
            }
        }
    }
    if (!IsKnownArchiveProcess(proc)) return {};

    if (proc == L"winrar.exe") {
        // WinRAR 解压路径和选项 (GETEXTRPATH) 与 压缩文件名和参数 (GETARC)
        if (hasOk && hasCancel && hasTab) {
            for (const auto& page : controls) {
                if (page.type != L"#32770") continue;
                auto combo = findCtrl(L"ComboBox", 101, false, page.window, true);
                auto tree = findCtrl(L"SysTreeView32", 104, false, page.window, true);
                auto display = findCtrl(L"Button", 102, false, page.window, true);
                auto newFolder = findCtrl(L"Button", 103, false, page.window, true);
                if (combo && tree && display && newFolder) {
                    if (auto edit = comboEdit(combo->window, false)) {
                        return { DialogKind::ArchiveFolder, edit->window, display->window, false };
                    }
                }
                auto arcCombo = findCtrl(L"ComboBox", 102, false, page.window, true);
                auto browse = findCtrl(L"Button", 103, false, page.window, true);
                auto profiles = findCtrl(L"Button", 117, false, page.window, true);
                auto method = findCtrl(L"ComboBox", 112, false, page.window, true);
                if (arcCombo && browse && profiles && method) {
                    if (auto edit = comboEdit(arcCombo->window, false)) {
                        return { DialogKind::ArchiveFile, edit->window, nullptr, false };
                    }
                }
            }
            return {};
        }
        // WinRAR 向导 (WIZARDEXTR / WIZARDARC)
        bool hasWizardAction = findCtrl(L"Button", 12324, true) != nullptr || findCtrl(L"Button", 12325, true) != nullptr;
        if (hasCancel && hasWizardAction) {
            for (const auto& page : controls) {
                if (page.type != L"#32770" || !page.visible) continue;
                auto s100 = findCtrl(L"Static", 100, true, page.window, true);
                auto s102 = findCtrl(L"Static", 102, true, page.window, true);
                auto combo = findCtrl(L"ComboBox", 103, true, page.window, true);
                auto browse = findCtrl(L"Button", 104, true, page.window, true);
                if (s100 && s102 && combo && browse) {
                    if (auto edit = comboEdit(combo->window, true)) {
                        auto kind = LooksLikeArchiveFile(edit->text) ? DialogKind::ArchiveFile : DialogKind::ArchiveFolder;
                        return { kind, edit->window, nullptr, false };
                    }
                }
            }
            return {};
        }
        // WinRAR 修复压缩文件 (REPAIRARC)
        if (hasOk && hasCancel && !hasTab) {
            auto edit = findCtrl(L"Edit", 102, true);
            auto browse = findCtrl(L"Button", 103, true);
            auto rarOpt = findCtrl(L"Button", 105, true);
            auto zipOpt = findCtrl(L"Button", 106, true);
            if (edit && browse && rarOpt && zipOpt &&
                edit->parent == browse->parent && edit->parent == rarOpt->parent && edit->parent == zipOpt->parent) {
                return { DialogKind::ArchiveFolder, edit->window, nullptr, false };
            }
        }
        return {};
    }

    if (proc == L"7zg.exe" || proc == L"nanazipg.exe") {
        if (!hasOk || !hasCancel) return {};
        // 7-Zip / NanaZip 解压对话框 (DLG 3400)
        auto labelExtract = findCtrl(L"Static", 3401, true);
        auto combo = findCtrl(L"ComboBox", 100, true);
        auto browse = findCtrl(L"Button", 101, true);
        auto pathMode = findCtrl(L"ComboBox", 102, true);
        auto overwriteMode = findCtrl(L"ComboBox", 103, true);
        if (labelExtract && combo && browse && pathMode && overwriteMode) {
            if (auto edit = comboEdit(combo->window, true)) {
                return { DialogKind::ArchiveFolder, edit->window, nullptr, true };
            }
        }
        // 7-Zip / NanaZip 添加到压缩包对话框 (DLG 4000)
        auto labelArchive = findCtrl(L"Static", 4001, true);
        auto format = findCtrl(L"ComboBox", 104, true);
        if (labelArchive && combo && browse && format && pathMode) {
            if (auto edit = comboEdit(combo->window, true)) {
                return { DialogKind::ArchiveFile, edit->window, nullptr, false };
            }
        }
        return {};
    }

    if (proc == L"7zfm.exe" || proc == L"nanazip.exe" || proc == L"nanazip.modern.exe") {
        if (!hasOk || !hasCancel || hasTab) return {};
        // 7-Zip / NanaZip 文件管理器复制/移动/提取对话框 (DLG 96)
        auto label = findCtrl(L"Static", 100, true);
        auto combo = findCtrl(L"ComboBox", 101, true);
        auto browse = findCtrl(L"Button", 102, true);
        if (label && combo && browse) {
            if (auto edit = comboEdit(combo->window, true)) {
                return { DialogKind::ArchiveFolder, edit->window, nullptr, true };
            }
        }
        return {};
    }

    if (proc == L"explorer.exe") {
        // Windows 内置「提取压缩(Zipped)文件夹」向导 (zipfldr.dll DLG 162)
        bool hasExtractAction = hasOk || findCtrl(L"Button", 12325, true) != nullptr || findCtrl(L"Button", 12324, true) != nullptr;
        if (!hasCancel || !hasExtractAction) return {};
        auto edit = findCtrl(L"Edit", 1045, true);
        auto browse = findCtrl(L"Button", 1021, true);
        auto showFiles = findCtrl(L"Button", 1098, true);
        if (edit && browse && showFiles &&
            edit->parent == browse->parent && edit->parent == showFiles->parent &&
            (edit->style & (ES_READONLY | ES_PASSWORD | ES_MULTILINE)) == 0) {
            return { DialogKind::ArchiveFolder, edit->window, nullptr, false };
        }
        return {};
    }

    if (IsGenericArchiveProcess(proc)) {
        if (!hasOk || !hasCancel) return {};
        // 通用解压软件：仅接受唯一可见且当前内容为绝对路径的单行可编辑输入框，有歧义时不接管。
        const Control* candidate = nullptr;
        for (const auto& c : controls) {
            if (!c.visible || c.type != L"Edit") continue;
            if ((c.style & (ES_READONLY | ES_PASSWORD | ES_MULTILINE)) != 0) continue;
            if (!IsDriveOrUncPath(c.text)) continue;
            bool hiddenParentCombo = false;
            for (const auto& p : controls) {
                if (p.window == c.parent && p.type == L"ComboBox" && !p.visible) {
                    hiddenParentCombo = true;
                    break;
                }
            }
            if (hiddenParentCombo) continue;
            if (candidate) return {};
            candidate = &c;
        }
        if (candidate) {
            auto kind = LooksLikeArchiveFile(candidate->text) ? DialogKind::ArchiveFile : DialogKind::ArchiveFolder;
            return { kind, candidate->window, nullptr, false };
        }
    }
    return {};
}
// 注册与注销都在接收 WM_HOTKEY 的线程执行，失败的键不会被当作已注册。
struct Hotkeys {
    HWND dialog=nullptr; bool direct=false,menu=false;
    template<class Register,class Unregister> void Change(HWND next,Register reg,Unregister unreg){
        if(next==dialog)return;
        if(direct)unreg(1);if(menu)unreg(2);
        direct=menu=false;dialog=next;
        if(next){direct=reg(1);menu=reg(2);}
    }
};
// 对话框地址栏的文字是「地址: D:\\图片」；系统文件夹只写名字（「地址: 下载」），name 给出那个名字。
struct Address { std::wstring path,name; };
inline Address ParseAddress(const std::wstring& text){
    for(size_t i=0;i+2<text.size();++i){
        bool drive=iswalpha(text[i])&&text[i+1]==L':'&&text[i+2]==L'\\'&&(i==0||iswspace(text[i-1]));
        if(drive||(text[i]==L'\\'&&text[i+1]==L'\\'))return {text.substr(i),L""};
    }
    auto colon=text.find_first_of(L":：");
    if(colon==std::wstring::npos)return {};
    auto start=text.find_first_not_of(L" \u00a0",colon+1);
    return {L"",start==std::wstring::npos?L"":text.substr(start)};
}
struct Entry { HWND window=nullptr; std::wstring path,name; bool recent=false; unsigned long long order=0; };
inline std::wstring Key(std::wstring path){
    std::replace(path.begin(),path.end(),L'/',L'\\');
    while(path.size()>3&&path.back()==L'\\')path.pop_back();
    if(!path.empty())CharLowerBuffW(path.data(),static_cast<DWORD>(path.size()));
    return path;
}
template<class Exists> std::vector<Entry> Select(std::vector<Entry> entries,Exists exists,bool showRecent=true,int recentLimit=8){
    std::stable_sort(entries.begin(),entries.end(),[](const Entry& a,const Entry& b){return a.recent!=b.recent?!a.recent:a.order>b.order;});
    std::vector<Entry> result;std::vector<std::wstring> seen;int recent=0;
    for(auto& e:entries){
        if(e.recent&&!showRecent)continue;
        // 仅接受绝对文件系统目录；虚拟 Shell 位置和文件都过滤。
        if(e.path.empty()||!((e.path.size()>2&&e.path[1]==L':'&&e.path[2]==L'\\')||e.path.rfind(L"\\\\",0)==0)||!exists(e.path))continue;
        auto key=Key(e.path);if(std::find(seen.begin(),seen.end(),key)!=seen.end())continue;
        if(e.recent&&recent>=recentLimit)continue;
        seen.push_back(key);if(e.recent)recent++;result.push_back(std::move(e));
    }
    return result;
}
}
