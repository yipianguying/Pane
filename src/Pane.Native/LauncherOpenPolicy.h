#pragma once
#include <windows.h>
#include <shellapi.h>

namespace pane {
enum class LauncherOpenAction { Open, Default, Stop };

constexpr const wchar_t* launcherOpenVerb(LauncherOpenAction action) {
 return action==LauncherOpenAction::Open?L"open":action==LauncherOpenAction::Default?L"openas":nullptr;
}

// 无关联重试必须弹出系统「打开方式」对话框，调用方据此去掉 SEE_MASK_FLAG_NO_UI。
constexpr bool launcherOpenShowsDialog(LauncherOpenAction action) {
 return action==LauncherOpenAction::Default;
}

// 优先采用 GetLastError 的精确错误；兼容码仅在没有精确错误时兜底。
// ShellExecuteExW 失败时并不总是设置 GetLastError（Win10 上常见返回 0），只在 hInstApp 里留下
// SE_ERR_* 兼容码；这里把两种情况统一成精确的 Win32 错误码，避免所有失败被折叠成 0。
constexpr DWORD launcherOpenError(DWORD error,INT_PTR shellError){
 if(error!=ERROR_SUCCESS)return error;
 if(shellError>32)return ERROR_GEN_FAILURE;
 // shellapi.h 只在较新的 IE 宏下给出全部 SE_ERR_*；这里按文档值列出用到的几个。
 constexpr INT_PTR SeFileNotFound=2,SePathNotFound=3,SeTimeout=15;
 switch(shellError){
  case SeFileNotFound:return ERROR_FILE_NOT_FOUND;
  case SePathNotFound:return ERROR_PATH_NOT_FOUND;
  case SE_ERR_ACCESSDENIED:return ERROR_ACCESS_DENIED;
  case SE_ERR_SHARE:return ERROR_SHARING_VIOLATION;
  case SE_ERR_ASSOCINCOMPLETE:case SE_ERR_DDETIMEOUT:case SE_ERR_DDEFAIL:case SE_ERR_DDEBUSY:case SE_ERR_NOASSOC:
   return ERROR_NO_ASSOCIATION;
  case SE_ERR_DLLNOTFOUND:return ERROR_MOD_NOT_FOUND;
  case SeTimeout:return ERROR_TIMEOUT;
  case SE_ERR_OOM:return ERROR_NOT_ENOUGH_MEMORY;
  default:return ERROR_GEN_FAILURE;
 }
}

// 默认动作之后必定结束，Shell 位置保留原来的单次 open 路径。
constexpr LauncherOpenAction nextLauncherOpenAction(LauncherOpenAction current,bool succeeded,
 DWORD error,INT_PTR shellError,bool shellLocation) {
 if(current!=LauncherOpenAction::Open||succeeded||shellLocation)return LauncherOpenAction::Stop;
 if(error==ERROR_NO_ASSOCIATION||(error==ERROR_SUCCESS&&shellError==SE_ERR_NOASSOC))
  return LauncherOpenAction::Default;
 return LauncherOpenAction::Stop;
}
}
