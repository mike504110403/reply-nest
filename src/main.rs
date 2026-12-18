#![windows_subsystem = "windows"]
mod hook;
mod switch;
use windows_sys::Win32::UI::Controls::{DRAWITEMSTRUCT, MEASUREITEMSTRUCT, ODT_MENU};
mod input;
mod library;
mod picker;
mod trigger;
use library::{Library, Phrase};
use std::{
    env,
    mem::{size_of, zeroed},
    path::PathBuf,
    process::Command,
    ptr::{null, null_mut},
    sync::{atomic::Ordering::SeqCst, Arc},
    thread,
    time::Duration,
};
use windows_sys::{
    core::w,
    Win32::{
        Foundation::*,
        System::{
            Diagnostics::ToolHelp::*, LibraryLoader::GetModuleHandleW,
            RemoteDesktop::ProcessIdToSessionId, Threading::CreateMutexW,
        },
        UI::{Input::KeyboardAndMouse::*, Shell::*, WindowsAndMessaging::*},
    },
};
const TRAY: u32 = WM_APP + 1;
const FAILED: u32 = WM_APP + 2;
const OPEN: u32 = WM_APP + 3;
const RELOAD: u32 = WM_APP + 4;
const TOGGLE: u32 = WM_APP + 5;
const QUERY: u32 = WM_APP + 6;
const SEARCH_COPY: u32 = WM_APP + 8;
static EXPLORER: std::sync::atomic::AtomicU32 = std::sync::atomic::AtomicU32::new(0);
const CLASS: *const u16 = w!("ReplyNest.Core.2");
fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain([0]).collect()
}
fn path() -> PathBuf {
    PathBuf::from(env::var_os("APPDATA").expect("APPDATA"))
        .join("ReplyNest")
        .join("phrases.yml")
}
fn editor() -> Command {
    Command::new(
        env::current_exe()
            .unwrap()
            .with_file_name("ReplyNest.Editor.exe"),
    )
}
fn message(s: &str) {
    unsafe {
        MessageBoxW(
            null_mut(),
            wide(s).as_ptr(),
            w!("ReplyNest"),
            MB_ICONWARNING,
        );
    }
}
unsafe fn espanso() -> bool {
    let snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if snap == INVALID_HANDLE_VALUE {
        return true;
    }
    let mut e: PROCESSENTRY32W = zeroed();
    e.dwSize = size_of::<PROCESSENTRY32W>() as _;
    let (mut session, mut other) = (0, 0);
    ProcessIdToSessionId(std::process::id(), &mut session);
    let mut found = false;
    let mut ok = Process32FirstW(snap, &mut e);
    while ok != 0 {
        if matches!(e.szExeFile[0], 69 | 101)
            && String::from_utf16_lossy(&e.szExeFile)
                .trim_end_matches('\0')
                .eq_ignore_ascii_case("espansod.exe")
            && ProcessIdToSessionId(e.th32ProcessID, &mut other) != 0
            && other == session
        {
            found = true;
            break;
        }
        ok = Process32NextW(snap, &mut e);
    }
    CloseHandle(snap);
    found
}
unsafe fn icon(hwnd: HWND, action: u32, notice: &str) {
    let mut n: NOTIFYICONDATAW = zeroed();
    n.cbSize = size_of::<NOTIFYICONDATAW>() as _;
    n.hWnd = hwnd;
    n.uID = 1;
    n.uFlags = NIF_ICON | NIF_MESSAGE | NIF_TIP;
    n.uCallbackMessage = TRAY;
    let on = hook::ACTIVE.load(SeqCst);
    n.hIcon = LoadIconW(GetModuleHandleW(null()), if on { 1 as _ } else { 2 as _ });
    if n.hIcon.is_null() {
        n.hIcon = LoadIconW(null_mut(), IDI_APPLICATION)
    }
    let tip = wide(if on {
        "ReplyNest · 展開中"
    } else {
        "ReplyNest · 已暫停"
    });
    n.szTip[..tip.len()].copy_from_slice(&tip);
    if !notice.is_empty() {
        n.uFlags |= NIF_INFO;
        n.dwInfoFlags = NIIF_INFO;
        let msg = wide(notice);
        n.szInfo[..msg.len()].copy_from_slice(&msg);
        let name = wide("ReplyNest");
        n.szInfoTitle[..name.len()].copy_from_slice(&name);
    }
    Shell_NotifyIconW(action, &n);
}
unsafe fn search(hwnd: HWND, copy: bool, lib: Arc<Library>) {
    if hook::SEARCH.swap(true, SeqCst) {
        return;
    }
    hook::invalidate();
    let target = hook::Target::current().filter(|_| !copy);
    let h = hwnd as isize;
    thread::spawn(move || {
        let initial = hook::ticket();
        let origin = target.and_then(|t| {
            if t.valid(initial) {
                input::capture().filter(|_| t.valid(initial))
            } else {
                None
            }
        });
        let result = if origin.is_some() {
            picker::choose(&lib.rows)
        } else {
            picker::choose_for_copy(&lib.rows)
        };
        let serial = hook::ticket();
        if let Some(t) = target {
            let fg = GetForegroundWindow();
            if fg.is_null() || fg as isize == t.top || {
                let mut pid = 0;
                GetWindowThreadProcessId(fg, &mut pid);
                pid == std::process::id()
            } {
                SetForegroundWindow(t.top as _);
            }
        }
        if let Some(body) = result {
            let ok = if let (Some(t), Some(origin)) = (target, origin.as_ref()) {
                for _ in 0..25 {
                    if (t.valid(serial)
                        && [1, 16, 17, 18]
                            .into_iter()
                            .all(|v| GetAsyncKeyState(v) >= 0))
                        || hook::ticket() != serial
                    {
                        break;
                    }
                    thread::sleep(Duration::from_millis(8))
                }
                t.valid(serial) && input::insert(t.top, &body, || t.valid(serial), origin)
            } else {
                input::copy(&body)
            };
            if !ok {
                PostMessageW(h as _, FAILED, 0, 0);
            }
        }
        hook::SEARCH.store(false, SeqCst);
    });
}
unsafe fn menu(h: HWND) -> u32 {
    let m = CreatePopupMenu();
    let settings = CreatePopupMenu();
    AppendMenuW(m, 0, 1, w!("開啟話術窩"));
    AppendMenuW(m, 0, 2, w!("搜尋話術\tCtrl+Alt+Space"));
    AppendMenuW(m, 0, 3, w!("批次匯入"));
    AppendMenuW(m, MF_SEPARATOR, 0, null());
    AppendMenuW(
        m,
        MF_OWNERDRAW,
        4,
        if hook::ACTIVE.load(SeqCst) {
            1 as _
        } else {
            2 as _
        },
    );
    let startup = path()
        .parent()
        .unwrap()
        .parent()
        .unwrap()
        .join(r"Microsoft\Windows\Start Menu\Programs\Startup\ReplyNest.lnk");
    AppendMenuW(
        settings,
        if startup.exists() { MF_CHECKED } else { 0 },
        5,
        w!("登入時啟動"),
    );
    AppendMenuW(settings, 0, 8, w!("觸發符號…"));
    AppendMenuW(settings, 0, 6, w!("開啟話術資料夾"));
    AppendMenuW(m, MF_POPUP, settings as _, w!("設定"));
    AppendMenuW(m, MF_SEPARATOR, 0, null());
    AppendMenuW(m, 0, 7, w!("結束 ReplyNest"));
    let mut p = zeroed();
    GetCursorPos(&mut p);
    SetForegroundWindow(h);
    let cmd = TrackPopupMenu(m, TPM_RETURNCMD | TPM_RIGHTBUTTON, p.x, p.y, 0, h, null());
    PostMessageW(h, WM_NULL, 0, 0);
    DestroyMenu(m);
    cmd as _
}
unsafe extern "system" fn proc(h: HWND, m: u32, w: WPARAM, l: LPARAM) -> LRESULT {
    match m {
        WM_MEASUREITEM if l != 0 => {
            let item = &mut *(l as *mut MEASUREITEMSTRUCT);
            if item.CtlType == ODT_MENU && item.itemID == 4 {
                item.itemHeight = 32;
                item.itemWidth = 150;
                return 1;
            }
        }
        WM_DRAWITEM if l != 0 => {
            let item = &*(l as *const DRAWITEMSTRUCT);
            if item.CtlType == ODT_MENU && item.itemID == 4 {
                switch::draw(item);
                return 1;
            }
        }
        QUERY => return hook::ACTIVE.load(SeqCst) as isize + 1,
        v if v != 0 && v == EXPLORER.load(SeqCst) => {
            icon(h, NIM_ADD, "");
            return 0;
        }
        WM_ACTIVATEAPP if w == 0 => {
            // A tray menu must not outlive the foreground app switch.
            EndMenu();
        }
        WM_CLOSE => {
            PostQuitMessage(0);
            return 0;
        }
        OPEN | RELOAD | TOGGLE | SEARCH_COPY | TRAY => {
            PostMessageW(h, m + 100, w, l);
            return 0;
        }
        _ => {}
    }
    DefWindowProcW(h, m, w, l)
}
fn main() {
    unsafe { run() }
}
unsafe fn run() {
    let tray = env::args().any(|s| s == "--tray");
    let mutex = CreateMutexW(null(), 0, w!("Local\\ReplyNestV1"));
    if mutex.is_null() {
        message("無法啟動 ReplyNest");
        return;
    }
    if GetLastError() == ERROR_ALREADY_EXISTS {
        let h = FindWindowW(CLASS, null());
        if h.is_null() {
            message("請先從系統匣結束舊版 ReplyNest。")
        } else if !tray {
            PostMessageW(h, OPEN, 0, 0);
        }
        return;
    }
    let instance = GetModuleHandleW(null());
    let wc = WNDCLASSW {
        lpfnWndProc: Some(proc),
        hInstance: instance,
        lpszClassName: CLASS,
        ..zeroed()
    };
    RegisterClassW(&wc);
    let h = CreateWindowExW(
        0,
        CLASS,
        w!("ReplyNest Core"),
        0,
        0,
        0,
        0,
        0,
        null_mut(),
        null_mut(),
        instance,
        null(),
    );
    if h.is_null() {
        message("無法建立常駐視窗");
        return;
    }
    let file = path();
    let mut lib = Arc::new(Library::empty());
    let mut loaded = false;
    let installed = hook::start(h as isize);
    let hot = RegisterHotKey(h, 81, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 32) != 0;
    let explorer = RegisterWindowMessageW(w!("TaskbarCreated"));
    EXPLORER.store(explorer, SeqCst);
    icon(h, NIM_ADD, "");
    let mut paused = !installed || espanso();
    let mut child: Option<std::process::Child> = None;
    let mut m: MSG = zeroed();
    SetTimer(h, 1, 15000, None);
    PostMessageW(h, RELOAD, 0, 0);
    if !tray
        || (!file.exists()
            && file
                .ancestors()
                .nth(2)
                .unwrap()
                .join(r"espanso\match\replynest.yml")
                .exists())
    {
        PostMessageW(h, OPEN, 0, 0);
    }
    if !hot {
        message("Ctrl + Alt + Space 已被占用，請從系統匣搜尋。")
    }
    if !installed {
        message("無法啟用鍵盤監聽。")
    }
    while GetMessageW(&mut m, null_mut(), 0, 0) > 0 {
        let mut cmd = 0;
        match m.message {
            WM_HOTKEY if m.wParam == 81 => search(h, false, lib.clone()),
            v if v == TRAY + 100 => match m.lParam as u32 {
                WM_LBUTTONDBLCLK => cmd = 1,
                WM_RBUTTONUP => cmd = menu(h),
                _ => {}
            },
            FAILED => icon(h, NIM_MODIFY, "未能確認輸入位置，請用系統匣搜尋並複製。"),
            v if v == RELOAD + 100 => {
                hook::ACTIVE.store(false, SeqCst);
                hook::invalidate();
                match Library::read(&file) {
                    Ok(db) => {
                        lib = Arc::new(db);
                        loaded = true;
                    }
                    Err(_) => {
                        lib = Arc::new(Library::empty());
                        loaded = false;
                    }
                }
                hook::load(lib.clone());
                hook::ACTIVE.store(loaded && !paused, SeqCst);
                icon(
                    h,
                    NIM_MODIFY,
                    if !loaded {
                        "話術檔讀取失敗，已停止展開。"
                    } else if paused && installed && espanso() {
                        "已暫停展開，請確認 Espanso 已結束。"
                    } else {
                        ""
                    },
                );
            }
            v if v == OPEN + 100 => cmd = 1,
            v if v == TOGGLE + 100 => cmd = 4,
            v if v == SEARCH_COPY + 100 => cmd = 2,
            WM_TIMER if m.wParam == 1 => {
                if !paused && espanso() {
                    paused = true;
                    hook::ACTIVE.store(false, SeqCst);
                    hook::invalidate();
                    icon(h, NIM_MODIFY, "偵測到 Espanso，已暫停展開。")
                }
            }
            v if v == explorer && v != 0 => icon(h, NIM_ADD, ""),
            _ => {
                TranslateMessage(&m);
                DispatchMessageW(&m);
            }
        }
        match cmd {
            1 | 3 | 8 => {
                let running = child
                    .as_mut()
                    .is_some_and(|c| matches!(c.try_wait(), Ok(None)));
                if running {
                    let pid = child.as_ref().unwrap().id();
                    AllowSetForegroundWindow(pid);
                    PostMessageW(
                        HWND_BROADCAST,
                        RegisterWindowMessageW(w!("ReplyNest.Editor.Restore.2")),
                        cmd as _,
                        0,
                    );
                } else {
                    match editor()
                        .arg(match cmd {
                            3 => "--import",
                            8 => "--trigger",
                            _ => "--open",
                        })
                        .spawn()
                    {
                        Ok(c) => {
                            hook::EDITOR.store(c.id(), SeqCst);
                            child = Some(c)
                        }
                        Err(_) => message("無法開啟話術管理器。"),
                    }
                }
            }
            2 => search(h, true, lib.clone()),
            4 => {
                paused = !paused || !installed || espanso();
                hook::invalidate();
                hook::ACTIVE.store(!paused && loaded, SeqCst);
                icon(
                    h,
                    NIM_MODIFY,
                    if paused && espanso() {
                        "請先關閉 Espanso。"
                    } else {
                        ""
                    },
                );
            }
            5 => {
                let _ = editor().arg("--startup").spawn();
            }
            6 => {
                let _ = Command::new("explorer.exe")
                    .arg(file.parent().unwrap())
                    .spawn();
            }
            7 => {
                if let Some(c) = child.as_mut() {
                    if matches!(c.try_wait(), Ok(None)) {
                        message("請先關閉話術管理視窗，再結束 ReplyNest。");
                        continue;
                    }
                }
                break;
            }
            _ => {}
        }
    }
    hook::ACTIVE.store(false, SeqCst);
    icon(h, NIM_DELETE, "");
    UnregisterHotKey(h, 81);
    DestroyWindow(h);
    CloseHandle(mutex);
}
