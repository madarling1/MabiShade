#pragma once
#include <charconv>
#include <shlobj.h>
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "ole32.lib")

namespace mw {
// This file belongs to the tray application. ReShade's INI files are read only.
static wchar_t panelPath[32768]{};
constexpr wchar_t trayEvent[] = L"Local\\MabiShade.TrayRunning.15";
constexpr wchar_t panelLiveEvent[] = L"Local\\MabiWarning15.Ready";
struct PanelData {
    // 0: use ReShade, 1: use tray, 2: paused from tray.
    int mode = 0;
    Options values{};
};
inline bool decodePanel(const char* data, size_t bytes, PanelData &result) noexcept {
    if (bytes < 5 || bytes > 128 || memcmp(data, "MW13 ", 5)) return false;
    const char *p=data+5, *last=data+bytes;
    auto skip=[&]() {
        while(p<last && (*p==' '||*p=='\n'||*p=='\r'||*p=='\t'))++p;
    };
    int q[9]{};
    for(int &v:q) {
        skip();
        auto f=std::from_chars(p,last,v);
        if(f.ec!=std::errc() || v<0 || v>255)return false;
        p=f.ptr;
        if(p!=last && *p!=' ' && *p!='\r' && *p!='\n' && *p!='\t')return false;
    }
    skip();
    if(p!=last || q[0]>2 || q[7]<18 || q[7]>100 || q[8]>100)return false;
    PanelData out{};
    out.mode=q[0];
    for(int i=0;i<3;i++) {
        out.values.early[i]=float(q[1+i])/255.f;
        out.values.full[i]=float(q[4+i])/255.f;
    }
    out.values.earlyLevel=float(q[7])/100.f;
    out.values.strength=float(q[8])/100.f;
    result=out;
    return true;
}
struct Panel {
    HANDLE ready=nullptr;
    bool wasReady=false, trayActive=false;
    ULONGLONG next=0;
    FILETIME updated{};
    PanelData state{};
    void start() noexcept {
        PWSTR home=nullptr;
        panelPath[0]=0;
        if(FAILED(SHGetKnownFolderPath(FOLDERID_LocalAppData,0,nullptr,&home)))return;
        // Keep profiles from installations made before the product rename.
        const auto count=swprintf_s(panelPath,L"%s\\MabiShade\\install.txt",home);
        const bool modern=count>0 && GetFileAttributesW(panelPath)!=INVALID_FILE_ATTRIBUTES;
        const auto n=swprintf_s(panelPath,modern?L"%s\\MabiShade\\장판색상.txt":L"%s\\MabiWarning\\장판색상.txt",home);
        CoTaskMemFree(home);
        if(n<=0)return;
        ready=CreateEventW(nullptr,TRUE,FALSE,panelLiveEvent);
        wasReady=false;trayActive=false;next=0;updated={};state={};
    }
    void stop() noexcept {
        trayActive=false;
        if(ready){ResetEvent(ready);CloseHandle(ready);ready=nullptr;}
    }
    void status(bool active) noexcept {
        if(!ready || active==wasReady)return;
        if(active)SetEvent(ready);else ResetEvent(ready);
        wasReady=active;
    }
    // At most one stat per 160 ms. Read the small record only after replacement.
    void poll() noexcept {
        auto now=GetTickCount64();
        if(now<next)return;
        next=now+160;
        // Never retain this handle between polls. Even an unexpected exit must stop filtering.
        HANDLE signal=OpenEventW(SYNCHRONIZE,FALSE,trayEvent);
        trayActive=signal && WaitForSingleObject(signal,0)==WAIT_OBJECT_0;
        if(signal)CloseHandle(signal);
        if(!trayActive)return;
        WIN32_FILE_ATTRIBUTE_DATA attr{};
        if(!GetFileAttributesExW(panelPath,GetFileExInfoStandard,&attr)){
            DWORD code=GetLastError();
            if(code==ERROR_FILE_NOT_FOUND || code==ERROR_PATH_NOT_FOUND){
                state={};updated={};
            }
            return;
        }
        if(CompareFileTime(&updated,&attr.ftLastWriteTime)==0)return;
        if((attr.dwFileAttributes & (FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_DIRECTORY)) ||
           attr.nFileSizeHigh || attr.nFileSizeLow>128){state={};return;}
        HANDLE file=CreateFileW(panelPath,GENERIC_READ,
            FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,
            FILE_ATTRIBUTE_NORMAL|FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
        if(file==INVALID_HANDLE_VALUE)return;
        char buf[129]{};DWORD n=0;
        bool ok=ReadFile(file,buf,sizeof(buf),&n,nullptr)!=FALSE;
        CloseHandle(file);
        if(!ok || n!=attr.nFileSizeLow)return;
        updated=attr.ftLastWriteTime;
        PanelData check{};
        if(!decodePanel(buf,n,check)){state={};return;}
        state=check;
    }
    bool apply(Options &cfg) const noexcept {
        if(!trayActive || state.mode==2)return false;
        if(state.mode==1)cfg=state.values;
        return cfg.strength>0.f;
    }
};
} // namespace mw
