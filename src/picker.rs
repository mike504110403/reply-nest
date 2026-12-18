//! Transient popup. The caller owns the foreground target and restores it after selection.
use crate::Phrase;
use std::{
    cell::RefCell,
    mem::{size_of, zeroed},
    ptr::{null, null_mut},
};
use windows_sys::{
    core::w,
    Win32::{
        Foundation::*,
        Graphics::Gdi::*,
        System::LibraryLoader::GetModuleHandleW,
        UI::{Controls::*, Input::KeyboardAndMouse::*, WindowsAndMessaging::*},
    },
};

const WIDTH: i32 = 530;
const HEIGHT: i32 = 372;
const ROW: i32 = 63;
const BLUE: u32 = 0x914f1d;
const MUTED: u32 = 0x856248;
const INK: u32 = 0x422916;
const CLASS: *const u16 = w!("ReplyNest.Picker");
const ACCEPT: u32 = WM_APP + 1;
const DISMISS: u32 = WM_APP + 2;

fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain([0]).collect()
}

fn matches<const N: usize>(term: &str, fields: [&str; N]) -> bool {
    term.is_empty() || fields.into_iter().any(|s| s.to_lowercase().contains(term))
}

fn place(x: i32, y: i32, area: RECT, w: i32, h: i32, offset: i32) -> (i32, i32) {
    let mut left = x - w - 12;
    if left < area.left && x + 12 + w <= area.right {
        left = x + 12;
    }
    (
        left.min(area.right - w).max(area.left),
        (y - offset).min(area.bottom - h).max(area.top),
    )
}

unsafe fn position(copy: bool, bounds: RECT) -> (i32, i32) {
    let mut p: POINT = zeroed();
    GetCursorPos(&mut p);
    let mut gui = GUITHREADINFO {
        cbSize: size_of::<GUITHREADINFO>() as _,
        ..zeroed()
    };
    if !copy
        && GetGUIThreadInfo(0, &mut gui) != 0
        && !gui.hwndCaret.is_null()
        && gui.rcCaret.bottom > gui.rcCaret.top
    {
        let mut caret = POINT {
            x: gui.rcCaret.left,
            y: gui.rcCaret.top.midpoint(gui.rcCaret.bottom),
        };
        if ClientToScreen(gui.hwndCaret, &mut caret) != 0
            && !MonitorFromPoint(caret, MONITOR_DEFAULTTONULL).is_null()
        {
            p = caret;
        }
    }
    let mut info = MONITORINFO {
        cbSize: size_of::<MONITORINFO>() as _,
        ..zeroed()
    };
    if GetMonitorInfoW(MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST), &mut info) == 0 {
        return (0, 0);
    }
    place(
        p.x,
        p.y,
        info.rcWork,
        bounds.right - bounds.left,
        bounds.bottom - bounds.top,
        38 - bounds.top,
    )
}

struct Font(HFONT);
impl Font {
    unsafe fn new(size: i32, weight: i32) -> Self {
        Self(CreateFontW(
            -size,
            0,
            0,
            0,
            weight,
            0,
            0,
            0,
            DEFAULT_CHARSET as _,
            0,
            0,
            CLEARTYPE_QUALITY as _,
            0,
            w!("Microsoft JhengHei UI"),
        ))
    }
}
impl Drop for Font {
    fn drop(&mut self) {
        unsafe {
            DeleteObject(self.0);
        }
    }
}

unsafe fn label(dc: HDC, font: &Font, s: &str, mut r: RECT, color: u32, flags: u32) {
    let old = SelectObject(dc, font.0);
    SetTextColor(dc, color);
    SetBkMode(dc, TRANSPARENT as _);
    let text = wide(s);
    DrawTextW(
        dc,
        text.as_ptr(),
        -1,
        &mut r,
        DT_SINGLELINE | DT_NOPREFIX | DT_VCENTER | DT_END_ELLIPSIS | flags,
    );
    SelectObject(dc, old);
}

struct Picker<'a> {
    rows: &'a [Phrase],
    copy: bool,
    input: HWND,
    list: HWND,
    hits: RefCell<Vec<usize>>,
    normal: Font,
    title: Font,
    small: Font,
}

impl Picker<'_> {
    unsafe fn update(&self, window: HWND) {
        let mut query = [0u16; 513];
        let count = GetWindowTextW(self.input, query.as_mut_ptr(), query.len() as i32);
        let term = String::from_utf16_lossy(&query[..count as usize])
            .trim()
            .to_lowercase();
        let hits: Vec<_> = self
            .rows
            .iter()
            .enumerate()
            .filter(|(_, r)| matches(&term, [&r.display, &r.key, &r.title, &r.body]))
            .map(|(i, _)| i)
            .collect();
        let n = hits.len();
        SendMessageW(self.list, WM_SETREDRAW, 0, 0);
        self.hits.replace(hits);
        SendMessageW(self.list, LB_SETCOUNT, n, 0);
        if n > 0 {
            SendMessageW(self.list, LB_SETCURSEL, 0, 0);
            SendMessageW(self.list, LB_SETTOPINDEX, 0, 0);
        }
        SendMessageW(self.list, WM_SETREDRAW, 1, 0);
        InvalidateRect(self.list, null(), 1);
        InvalidateRect(
            window,
            &RECT {
                left: 0,
                top: 330,
                right: WIDTH,
                bottom: HEIGHT,
            },
            0,
        );
    }
    unsafe fn selected(&self) -> Option<usize> {
        let index = SendMessageW(self.list, LB_GETCURSEL, 0, 0);
        self.hits.borrow().get(index as usize).copied()
    }
    unsafe fn step(&self, down: bool) {
        let i = SendMessageW(self.list, LB_GETCURSEL, 0, 0);
        let n = self.hits.borrow().len() as isize;
        let next = i + if down { 1 } else { -1 };
        if (0..n).contains(&next) {
            SendMessageW(self.list, LB_SETCURSEL, next as usize, 0);
        }
        SetFocus(self.input);
    }
    // Render into one row-sized buffer so selection changes never expose a blank background.
    unsafe fn draw_row(&self, item: &DRAWITEMSTRUCT) {
        let Some(&i) = self.hits.borrow().get(item.itemID as usize) else {
            return;
        };
        let row = &self.rows[i];
        let rect = item.rcItem;
        let width = rect.right - rect.left;
        let height = rect.bottom - rect.top;
        if width <= 0 || height <= 0 {
            return;
        }
        let dc = CreateCompatibleDC(item.hDC);
        if dc.is_null() {
            return;
        }
        let bmp = CreateCompatibleBitmap(item.hDC, width, height);
        if bmp.is_null() {
            DeleteDC(dc);
            return;
        }
        let old = SelectObject(dc, bmp);
        let area = RECT {
            left: 0,
            top: 0,
            right: width,
            bottom: height,
        };
        FillRect(dc, &area, GetStockObject(WHITE_BRUSH));
        if item.itemState & ODS_SELECTED != 0 {
            SelectObject(dc, GetStockObject(NULL_PEN));
            SelectObject(dc, GetStockObject(DC_BRUSH));
            SetDCBrushColor(dc, 0xfaeee2);
            RoundRect(dc, 0, 1, width - 2, height - 2, 14, 14);
        }
        label(
            dc,
            &self.title,
            &row.title,
            RECT {
                left: 12,
                top: 6,
                right: width - 138,
                bottom: 30,
            },
            INK,
            0,
        );
        label(
            dc,
            &self.title,
            &row.display,
            RECT {
                left: width - 134,
                top: 6,
                right: width - 15,
                bottom: 30,
            },
            BLUE,
            DT_RIGHT,
        );
        let preview: String = row
            .body
            .chars()
            .take(160)
            .map(|c| if c.is_control() { ' ' } else { c })
            .collect();
        label(
            dc,
            &self.small,
            &preview,
            RECT {
                left: 12,
                top: 31,
                right: width - 15,
                bottom: 54,
            },
            MUTED,
            0,
        );
        BitBlt(
            item.hDC, rect.left, rect.top, width, height, dc, 0, 0, SRCCOPY,
        );
        SelectObject(dc, old);
        DeleteObject(bmp);
        DeleteDC(dc);
    }
    unsafe fn paint(&self, hwnd: HWND) {
        let mut ps: PAINTSTRUCT = zeroed();
        let dc = BeginPaint(hwnd, &mut ps);
        FillRect(dc, &ps.rcPaint, GetStockObject(WHITE_BRUSH));
        let old = SelectObject(dc, GetStockObject(DC_PEN));
        SetDCPenColor(dc, BLUE);
        RoundRect(dc, 16, 15, WIDTH - 16, 61, 14, 14);
        SetDCPenColor(dc, MUTED);
        Ellipse(dc, 30, 29, 44, 43);
        MoveToEx(dc, 41, 40, null_mut());
        LineTo(dc, 48, 47);
        SelectObject(dc, old);
        let n = self.hits.borrow().len();
        let footer = RECT {
            left: 18,
            top: 331,
            right: WIDTH - 20,
            bottom: 363,
        };
        if n == 0 {
            label(
                dc,
                &self.small,
                "找不到話術，請換個關鍵字。    Esc  關閉",
                footer,
                MUTED,
                0,
            );
        } else {
            let action = if self.copy { "複製" } else { "插入" };
            label(
                dc,
                &self.small,
                &format!("↑ ↓  選擇      Enter  {action}      Esc  關閉"),
                footer,
                MUTED,
                0,
            );
            label(dc, &self.small, &format!("{n} 筆"), footer, MUTED, DT_RIGHT);
        }
        EndPaint(hwnd, &ps);
    }
}

// All windows and the borrowed picker state live on the same dedicated thread.
// The pointer is installed after creation and detached before the stack frame ends.
unsafe extern "system" fn proc(window: HWND, msg: u32, w: WPARAM, l: LPARAM) -> LRESULT {
    let data = GetWindowLongPtrW(window, GWLP_USERDATA) as *const Picker<'_>;
    if let Some(p) = data.as_ref() {
        match msg {
            WM_ACTIVATE if w & 0xffff == WA_INACTIVE as usize => {
                PostMessageW(window, WM_CLOSE, 0, 0);
                return 0;
            }
            WM_CLOSE => {
                PostMessageW(window, DISMISS, 0, 0);
                return 0;
            }
            WM_SETFOCUS => {
                SetFocus(p.input);
                return 0;
            }
            WM_COMMAND => {
                match (l as HWND, (w >> 16) as u32) {
                    (h, EN_CHANGE) if h == p.input => {
                        p.update(window);
                    }
                    (h, LBN_DBLCLK) if h == p.list => {
                        PostMessageW(window, ACCEPT, 0, 0);
                    }
                    _ => {}
                }
                return 0;
            }
            WM_DRAWITEM if l != 0 => {
                let item = &*(l as *const DRAWITEMSTRUCT);
                if item.hwndItem == p.list {
                    p.draw_row(item);
                    return 1;
                }
            }
            WM_PAINT => {
                p.paint(window);
                return 0;
            }
            WM_NCDESTROY => {
                SetWindowLongPtrW(window, GWLP_USERDATA, 0);
                PostQuitMessage(0);
            }
            _ => {}
        }
    }
    DefWindowProcW(window, msg, w, l)
}

pub fn choose(rows: &[Phrase]) -> Option<String> {
    unsafe { open(rows, false) }
}
pub fn choose_for_copy(rows: &[Phrase]) -> Option<String> {
    unsafe { open(rows, true) }
}

unsafe fn open(rows: &[Phrase], copy: bool) -> Option<String> {
    let module = GetModuleHandleW(null());
    let wc = WNDCLASSW {
        lpfnWndProc: Some(proc),
        hInstance: module,
        lpszClassName: CLASS,
        hCursor: LoadCursorW(null_mut(), IDC_ARROW),
        hbrBackground: GetStockObject(WHITE_BRUSH),
        ..zeroed()
    };
    if RegisterClassW(&wc) == 0 && GetLastError() != ERROR_CLASS_ALREADY_EXISTS {
        return None;
    }
    let style = WS_CAPTION | WS_SYSMENU | WS_POPUP | WS_CLIPCHILDREN;
    let ex = WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
    let mut r = RECT {
        left: 0,
        top: 0,
        right: WIDTH,
        bottom: HEIGHT,
    };
    AdjustWindowRectEx(&mut r, style, 0, ex);
    let (x, y) = position(copy, r);
    let window = CreateWindowExW(
        ex,
        CLASS,
        w!("ReplyNest   •   搜尋話術"),
        style,
        x,
        y,
        r.right - r.left,
        r.bottom - r.top,
        null_mut(),
        null_mut(),
        module,
        null(),
    );
    if window.is_null() {
        return None;
    }
    let input = CreateWindowExW(
        0,
        w!("EDIT"),
        null(),
        WS_CHILD | WS_VISIBLE | ES_AUTOHSCROLL as u32,
        56,
        27,
        445,
        24,
        window,
        1 as HMENU,
        module,
        null(),
    );
    let list = CreateWindowExW(
        0,
        w!("LISTBOX"),
        null(),
        WS_CHILD
            | WS_VISIBLE
            | WS_VSCROLL
            | (LBS_NOTIFY | LBS_OWNERDRAWFIXED | LBS_NODATA | LBS_NOINTEGRALHEIGHT) as u32,
        16,
        73,
        498,
        4 * ROW,
        window,
        2 as HMENU,
        module,
        null(),
    );
    if input.is_null() || list.is_null() {
        DestroyWindow(window);
        return None;
    }
    let p = Picker {
        rows,
        copy,
        input,
        list,
        hits: RefCell::new(Vec::new()),
        normal: Font::new(16, 400),
        title: Font::new(15, 600),
        small: Font::new(13, 400),
    };
    SetWindowLongPtrW(window, GWLP_USERDATA, (&p as *const Picker<'_>) as isize);
    SendMessageW(input, WM_SETFONT, p.normal.0 as _, 0);
    SendMessageW(input, EM_SETLIMITTEXT, 512, 0);
    SendMessageW(
        input,
        EM_SETCUEBANNER,
        1,
        w!("輸入名稱、快捷碼或內容") as isize,
    );
    SendMessageW(list, LB_SETITEMHEIGHT, 0, ROW as isize);
    p.update(window);
    ShowWindow(window, SW_SHOW);
    // A hidden startup show state can override the first ShowWindow call.
    if IsWindowVisible(window) == 0 {
        ShowWindow(window, SW_SHOW);
    }
    SetForegroundWindow(window);
    SetFocus(input);
    let mut m: MSG = zeroed();
    let mut picked = None;
    while GetMessageW(&mut m, null_mut(), 0, 0) > 0 {
        if m.hwnd == window {
            match m.message {
                WM_CLOSE | DISMISS => break,

                ACCEPT => {
                    if let Some(i) = p.selected() {
                        picked = Some(i);
                        break;
                    }
                    continue;
                }
                _ => {}
            }
        }
        if m.message == WM_KEYDOWN && (m.hwnd == input || m.hwnd == list || m.hwnd == window) {
            match m.wParam as u16 {
                VK_ESCAPE => break,
                VK_RETURN => {
                    if let Some(i) = p.selected() {
                        picked = Some(i);
                        break;
                    }
                    continue;
                }
                VK_DOWN | VK_UP => {
                    p.step(m.wParam as u16 == VK_DOWN);
                    continue;
                }
                _ => {}
            }
        }
        TranslateMessage(&m);
        DispatchMessageW(&m);
    }
    SetWindowLongPtrW(window, GWLP_USERDATA, 0);
    DestroyWindow(window);
    picked.map(|i| rows[i].body.clone())
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn picker_matches_all_fields() {
        let row = [":Tk", "客服問候", "歡迎！\r\nHello 🌷"];
        for query in ["", ":tk", "服問", "hello 🌷", "迎！"] {
            assert!(matches(query, row));
        }
        assert!(!matches("退款", row));
    }
    #[test]
    fn picker_position() {
        let area = RECT {
            left: -1920,
            top: 0,
            right: 0,
            bottom: 1040,
        };
        assert_eq!(place(-100, 200, area, 530, 390, 55), (-642, 145));
        assert_eq!(place(-1900, 20, area, 530, 390, 55), (-1888, 0));
        assert_eq!(place(-20, 1020, area, 530, 390, 55), (-562, 650));
    }
}
