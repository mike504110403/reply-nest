use crate::{input, Library};
use std::{
    cell::Cell,
    mem::{size_of, zeroed},
    ptr::null_mut,
    sync::{
        atomic::{AtomicBool, AtomicU32, AtomicU64, Ordering::*},
        mpsc::{sync_channel, SyncSender},
        Arc, OnceLock, RwLock,
    },
    thread,
    time::{Duration, Instant},
};
use windows_sys::Win32::{
    Foundation::*,
    System::LibraryLoader::GetModuleHandleW,
    UI::{Input::KeyboardAndMouse::*, WindowsAndMessaging::*},
};

pub static ACTIVE: AtomicBool = AtomicBool::new(false);
pub static EDITOR: AtomicU32 = AtomicU32::new(0);
pub static SEARCH: AtomicBool = AtomicBool::new(false);

static SERIAL: AtomicU64 = AtomicU64::new(0);
static LIB: OnceLock<RwLock<Arc<Library>>> = OnceLock::new();
static JOBS: OnceLock<SyncSender<Job>> = OnceLock::new();
struct Job {
    target: Target,
    serial: u64,
    lib: Arc<Library>,
    index: usize,
}
#[derive(Clone, Copy, PartialEq)]
pub struct Target {
    pub top: isize,
    field: isize,
    pid: u32,
}
impl Target {
    pub fn current() -> Option<Self> {
        unsafe {
            let top = GetForegroundWindow();
            let mut pid = 0;
            let tid = GetWindowThreadProcessId(top, &mut pid);
            let mut info: GUITHREADINFO = zeroed();
            info.cbSize = size_of::<GUITHREADINFO>() as _;
            if tid == 0
                || pid == std::process::id()
                || GetGUIThreadInfo(tid, &mut info) == 0
                || info.hwndFocus.is_null()
            {
                return None;
            }
            Some(Self {
                top: top as _,
                field: info.hwndFocus as _,
                pid,
            })
        }
    }
    pub fn valid(self, serial: u64) -> bool {
        serial == ticket() && Self::current() == Some(self)
    }
}
pub fn ticket() -> u64 {
    SERIAL.load(SeqCst)
}
pub fn invalidate() {
    SERIAL.fetch_add(1, SeqCst);
}
pub fn load(lib: Arc<Library>) {
    *LIB.get_or_init(|| RwLock::new(Arc::new(Library::empty())))
        .write()
        .unwrap() = lib;
    invalidate();
}
#[derive(Clone, Copy)]
struct Progress {
    target: Target,
    node: usize,
    when: Instant,
    switching: bool,
    serial: u64,
}
thread_local! {static STATE:Cell<Option<Progress>>=const{Cell::new(None)};}
fn down(k: i32) -> bool {
    unsafe { GetAsyncKeyState(k) < 0 }
}
fn letter(k: u32, shift: bool, caps: bool) -> Option<u8> {
    Some(match k {
        65..=90 => k as u8 + if shift ^ caps { 0 } else { 32 },
        48..=57 if !shift => k as u8,
        96..=105 => (k - 48) as u8,
        189 => {
            if shift {
                b'_'
            } else {
                b'-'
            }
        }
        _ => return None,
    })
}
// VK_PACKET carries a Unicode character rather than a keyboard-layout key.
fn character(k: u32, scan: u32, shift: bool, caps: bool) -> Option<u8> {
    if k == VK_PACKET as u32 {
        return u8::try_from(scan)
            .ok()
            .filter(|c| c.is_ascii_alphanumeric() || matches!(c, b':' | b'_' | b'-'));
    }
    if k == VK_OEM_1 as u32 && shift {
        return Some(b':');
    }
    letter(k, shift, caps)
}

// Remote clients may toggle and restore lock keys around each key event.
// These do not move the caret or change text. Keep both the prefix and any
// pending replacement alive. The actual character still uses current modifiers.
fn modifier_only(k: u32) -> bool {
    [
        VK_SHIFT, VK_LSHIFT, VK_RSHIFT, VK_CAPITAL, VK_NUMLOCK, VK_SCROLL,
    ]
    .into_iter()
    .any(|vk| k == u32::from(vk))
}

// A layout switch may take several seconds. Keep only the trie node and
// original target. Never refresh an expired prefix by repeatedly tapping Ctrl.
const SWITCH_LIMIT: Duration = Duration::from_secs(15);
impl Progress {
    fn can_continue(self, serial: u64, now: Instant) -> bool {
        let limit = if self.switching {
            SWITCH_LIMIT
        } else {
            Duration::from_millis(3500)
        };
        self.serial.wrapping_add(1) == serial && now.duration_since(self.when) <= limit
    }
}

fn switch_key(k: u32, ctrl: bool, alt: bool, win: bool) -> bool {
    if k == u32::from(VK_SPACE) {
        return !alt && (ctrl ^ win);
    }
    [
        VK_CONTROL,
        VK_LCONTROL,
        VK_RCONTROL,
        VK_MENU,
        VK_LMENU,
        VK_RMENU,
        VK_LWIN,
        VK_RWIN,
        VK_IME_ON,
        VK_IME_OFF,
        VK_KANA,
    ]
    .into_iter()
    .any(|vk| u32::from(vk) == k)
}

fn key(k: u32, scan: u32) {
    if modifier_only(k) {
        if matches!(k, 16 | 160 | 161) {
            if let Some(mut p) = STATE.take() {
                p.switching = true;
                STATE.set(Some(p));
            }
        }
        return;
    }
    let serial = SERIAL.fetch_add(1, SeqCst) + 1;
    let old = STATE.take();
    if !ACTIVE.load(SeqCst)
        || SEARCH.load(SeqCst)
        || (old.is_none() && k != VK_OEM_1 as u32 && k != VK_PACKET as u32)
    {
        return;
    }
    let ctrl = down(17);
    let alt = down(18);
    let win = down(91) || down(92);
    if down(1) {
        return;
    }
    if let Some(mut p) = old {
        if switch_key(k, ctrl, alt, win) {
            p.switching = true;
            if p.can_continue(serial, Instant::now()) && Target::current() == Some(p.target) {
                // Advance the prefix only. A queued replacement stays invalidated.
                p.serial = serial;
                STATE.set(Some(p));
            }
            return;
        }
    }
    if ctrl || alt || win {
        return;
    }
    let Some(c) = character(k, scan, down(16), unsafe { GetKeyState(20) } & 1 != 0) else {
        return;
    };
    if c == b':' {
        if let Some(target) = Target::current().filter(|t| t.pid != EDITOR.load(SeqCst)) {
            STATE.set(Some(Progress {
                target,
                node: 0,
                when: Instant::now(),
                switching: false,
                serial,
            }));
        }
        return;
    }
    let Some(p) = old else { return };
    if !p.can_continue(serial, Instant::now()) || Target::current() != Some(p.target) {
        return;
    }
    let Some(lib) = LIB.get().and_then(|l| l.try_read().ok()) else {
        return;
    };
    if let Some((node, hit)) = lib.step(p.node, c) {
        if let Some(index) = hit {
            if let Some(q) = JOBS.get() {
                let _ = q.try_send(Job {
                    target: p.target,
                    serial,
                    lib: lib.clone(),
                    index,
                });
            }
        } else {
            STATE.set(Some(Progress {
                target: p.target,
                node,
                when: Instant::now(),
                switching: false,
                serial,
            }));
        }
    }
}
fn accepts_input(flags: u32, extra: usize) -> bool {
    flags & LLKHF_LOWER_IL_INJECTED == 0
        && (flags & LLKHF_INJECTED == 0 || extra != input::INPUT_TAG)
}

unsafe extern "system" fn callback(code: i32, w: WPARAM, l: LPARAM) -> LRESULT {
    if code >= 0 && matches!(w as u32, WM_KEYDOWN | WM_SYSKEYDOWN) {
        let event = &*(l as *const KBDLLHOOKSTRUCT);
        if accepts_input(event.flags, event.dwExtraInfo) {
            key(event.vkCode, event.scanCode);
        } else if event.flags & LLKHF_LOWER_IL_INJECTED != 0 {
            invalidate();
        }
    }
    CallNextHookEx(null_mut(), code, w, l)
}
pub fn start(hwnd: isize) -> bool {
    let (tx, rx) = sync_channel::<Job>(1);
    if JOBS.set(tx).is_err() {
        return false;
    }
    thread::spawn(move || unsafe {
        let mut msg = zeroed();
        PeekMessageW(&mut msg, null_mut(), 0, 0, PM_NOREMOVE);
        for job in rx {
            let valid = || ACTIVE.load(SeqCst) && job.target.valid(job.serial);
            let row = &job.lib.rows[job.index];
            for _ in 0..80 {
                if !down(16) || !valid() {
                    break;
                }
                thread::sleep(Duration::from_millis(8))
            }
            if valid()
                && !down(16)
                && !input::expand(job.target.top, &row.key, &row.body, valid)
                && valid()
            {
                PostMessageW(hwnd as _, crate::FAILED, 0, 0);
            }
        }
    });
    let (ready, started) = sync_channel(1);
    thread::spawn(move || unsafe {
        let h = SetWindowsHookExW(
            WH_KEYBOARD_LL,
            Some(callback),
            GetModuleHandleW(std::ptr::null()),
            0,
        );
        let _ = ready.send(!h.is_null());
        if h.is_null() {
            return;
        }
        let mut m = zeroed();
        while GetMessageW(&mut m, null_mut(), 0, 0) > 0 {
            TranslateMessage(&m);
            DispatchMessageW(&m);
        }
        UnhookWindowsHookEx(h);
    });
    started.recv().unwrap_or(false)
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn layout_chords_do_not_include_search_or_editing() {
        let space = u32::from(VK_SPACE);
        assert!(switch_key(space, true, false, false));
        assert!(switch_key(space, false, false, true));
        assert!(!switch_key(space, false, false, false));
        assert!(!switch_key(space, true, true, false));
        for vk in [VK_LCONTROL, VK_RMENU, VK_LWIN, VK_IME_ON, VK_IME_OFF] {
            assert!(switch_key(vk.into(), false, false, false));
        }
        for vk in [VK_LEFT, VK_TAB, VK_BACK, VK_DELETE, VK_V, VK_HOME] {
            assert!(!switch_key(vk.into(), true, false, false));
        }
    }

    #[test]
    fn layout_switch_budget_is_bounded_and_respects_invalidation() {
        let now = Instant::now();
        let mut p = Progress {
            target: Target {
                top: 1,
                field: 2,
                pid: 3,
            },
            node: 1,
            when: now,
            serial: 41,
            switching: false,
        };
        let later = now + Duration::from_secs(4);
        assert!(!p.can_continue(42, later));
        p.switching = true;
        assert!(p.can_continue(42, later));
        assert!(!p.can_continue(43, later));
        assert!(!p.can_continue(42, now + Duration::from_secs(16)));
    }

    #[test]
    fn lock_sync_preserves_progress_but_navigation_cancels() {
        for vk in [VK_CAPITAL, VK_NUMLOCK, VK_SCROLL, VK_LSHIFT] {
            assert!(modifier_only(vk.into()));
        }
        for vk in [
            VK_BACK, VK_LEFT, VK_DELETE, VK_CONTROL, VK_MENU, VK_TAB, VK_HOME,
        ] {
            assert!(!modifier_only(vk.into()));
        }
    }
    #[test]
    fn remote_and_self_input() {
        assert!(accepts_input(LLKHF_INJECTED, 0));
        assert!(accepts_input(0, input::INPUT_TAG));
        assert!(!accepts_input(LLKHF_INJECTED, input::INPUT_TAG));
        assert!(!accepts_input(LLKHF_INJECTED | LLKHF_LOWER_IL_INJECTED, 0));
        let packet = |scan| character(VK_PACKET as u32, scan, true, true);
        assert_eq!(packet(58), Some(b':'));
        assert_eq!(packet(65), Some(b'A'));
        assert_eq!(packet(0xff1a), None);
        assert_eq!(packet(0x013a), None);
        assert_eq!(packet(32), None);
        assert_eq!(character(186, 0, true, false), Some(b':'));
        assert_eq!(character(186, 0, false, false), None);
    }
    #[test]
    fn case_and_keys() {
        assert_eq!(letter(65, false, true), Some(b'A'));
        assert_eq!(letter(65, true, true), Some(b'a'));
        assert_eq!(letter(189, true, false), Some(b'_'));
        assert_eq!(letter(49, true, false), None);
        assert_eq!(letter(97, false, false), Some(b'1'))
    }
}
