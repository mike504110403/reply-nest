//! Owner-drawn item in the native tray menu. No managed UI process is needed.
use windows_sys::Win32::{Graphics::Gdi::*, UI::Controls::*};
pub unsafe fn draw(item: &DRAWITEMSTRUCT) {
    let dc = item.hDC;
    let mut r = item.rcItem;
    let hot = item.itemState & ODS_SELECTED != 0;
    let on = item.itemData == 1;
    let saved = SaveDC(dc);
    FillRect(
        dc,
        &r,
        GetSysColorBrush(if hot { COLOR_HIGHLIGHT } else { COLOR_MENU }),
    );
    SetTextColor(
        dc,
        GetSysColor(if hot {
            COLOR_HIGHLIGHTTEXT
        } else {
            COLOR_MENUTEXT
        }),
    );
    SetBkMode(dc, TRANSPARENT as _);
    r.left += 22;
    let mut text: Vec<u16> = "自動展開".encode_utf16().collect();
    DrawTextW(
        dc,
        text.as_mut_ptr(),
        text.len() as _,
        &mut r,
        DT_SINGLELINE | DT_VCENTER,
    );
    let x = r.right - 48;
    let y = (r.top + r.bottom) / 2 - 9;
    SelectObject(dc, GetStockObject(NULL_PEN));
    SelectObject(dc, GetStockObject(DC_BRUSH));
    SetDCBrushColor(dc, if on { 0x914f1d } else { 0x9f9082 });
    RoundRect(dc, x, y, x + 36, y + 19, 18, 18);
    SetDCBrushColor(dc, 0xffffff);
    let left = x + if on { 19 } else { 3 };
    Ellipse(dc, left, y + 2, left + 15, y + 17);
    RestoreDC(dc, saved);
}
