//! Trigger verification and text insertion. Run on a worker, never in the hook.
use std::{
    mem::{size_of, zeroed},
    ptr::{copy_nonoverlapping, null, null_mut},
    thread::sleep,
    time::{Duration, Instant},
};
use windows::Win32::{System::Com::*, UI::Accessibility::*};
use windows_sys::{
    w,
    Win32::{
        Foundation::{GlobalFree, HWND},
        System::{DataExchange::*, Memory::*},
        UI::{
            Controls::{EM_GETPASSWORDCHAR, EM_GETSEL, EM_REPLACESEL, EM_SETSEL},
            Input::KeyboardAndMouse::*,
            WindowsAndMessaging::*,
        },
    },
};

pub fn expand(target: isize, key: &str, body: &str, valid: impl Fn() -> bool) -> bool {
    if !crate::trigger::valid_key(key) {
        return false;
    }
    replace(target, Some(key), body, valid, None)
}

// Retain the original UIA control across the popup, even for shared HWNDs.
pub struct Origin {
    element: Option<IUIAutomationElement>,
    _com: Option<Com>,
}
fn standard(field: HWND) -> Option<bool> {
    let mut name = [0u16; 128];
    let n = unsafe { GetClassNameW(field, name.as_mut_ptr(), name.len() as i32) };
    if n <= 0 {
        return None;
    }
    let class = String::from_utf16_lossy(&name[..n as usize]).to_ascii_lowercase();
    Some(class == "edit" || class.starts_with("windowsforms10.edit."))
}
pub fn capture() -> Option<Origin> {
    let field = focus();
    if standard(field)? {
        return writable(field).then_some(Origin {
            element: None,
            _com: None,
        });
    }
    unsafe {
        if CoInitializeEx(None, COINIT_MULTITHREADED).is_err() {
            return None;
        }
        let com = Com;
        let client: IUIAutomation =
            CoCreateInstance(&CUIAutomation, None, CLSCTX_INPROC_SERVER).ok()?;
        let element = client.GetFocusedElement().ok()?;
        verify(&client, &element, None).ok()?.then_some(Origin {
            element: Some(element),
            _com: Some(com),
        })
    }
}
pub fn insert(target: isize, body: &str, valid: impl Fn() -> bool, origin: &Origin) -> bool {
    replace(target, None, body, valid, Some(origin))
}

fn focus() -> HWND {
    unsafe {
        let mut info: GUITHREADINFO = zeroed();
        info.cbSize = size_of::<GUITHREADINFO>() as u32;
        if GetGUIThreadInfo(0, &mut info) != 0 {
            info.hwndFocus
        } else {
            null_mut()
        }
    }
}
fn replace(
    target: isize,
    key: Option<&str>,
    body: &str,
    valid: impl Fn() -> bool,
    origin: Option<&Origin>,
) -> bool {
    let start = Instant::now();
    let field = focus();
    if field.is_null() || target == 0 || body.is_empty() || body.contains('\0') {
        return false;
    }
    let ready = || unsafe {
        valid()
            && GetForegroundWindow() as isize == target
            && field == focus()
            && ![VK_LBUTTON, VK_SHIFT, VK_CONTROL, VK_MENU, VK_LWIN, VK_RWIN]
                .iter()
                .any(|&vk| GetAsyncKeyState(vk as i32) < 0)
            && start.elapsed() < Duration::from_millis(900)
    };
    if !ready() {
        return false;
    }
    match standard(field) {
        Some(true) if origin.is_none_or(|o| o.element.is_none()) => {
            edit(field, key, body, ready).is_some()
        }
        Some(false) if origin.is_none_or(|o| o.element.is_some()) => {
            automation(key, body, ready, origin.and_then(|o| o.element.as_ref()))
        }
        _ => false,
    }
}

fn payload(body: &str) -> Vec<u16> {
    body.replace("\r\n", "\n")
        .replace('\n', "\r\n")
        .encode_utf16()
        .chain([0])
        .collect()
}

// Use only system-marshalled messages below WM_USER for cross-process calls.
fn send(h: HWND, msg: u32, w: usize, l: isize) -> Option<usize> {
    let mut result = 0;
    unsafe {
        (SendMessageTimeoutW(
            h,
            msg,
            w,
            l,
            SMTO_ABORTIFHUNG | SMTO_ERRORONEXIT,
            90,
            &mut result,
        ) != 0)
            .then_some(result)
    }
}
fn writable(h: HWND) -> bool {
    unsafe {
        GetWindowLongW(h, GWL_STYLE) & (ES_PASSWORD | ES_READONLY) == 0
            && IsWindowEnabled(h) != 0
            && send(h, EM_GETPASSWORDCHAR, 0, 0) == Some(0)
    }
}
fn selection(h: HWND) -> Option<(usize, usize)> {
    let sel = send(h, EM_GETSEL, 0, 0)? as u32;
    (sel != u32::MAX).then_some(((sel & 0xffff) as usize, (sel >> 16) as usize))
}
fn before(h: HWND, key: &[u16]) -> Option<(usize, usize)> {
    let (pos, end) = selection(h)?;
    if pos != end || pos < key.len() || !writable(h) {
        return None;
    }
    let mut text = vec![0u16; end + 1];
    let begin = pos - key.len();
    (send(h, WM_GETTEXT, text.len(), text.as_mut_ptr() as isize)? == end
        && text[begin..end] == *key
        && (begin == 0 || text[begin - 1] != key[0]))
        .then_some((begin, end))
}
// IMEs can commit WM_CHAR after the key event and lock-state restoration.
// Never extend the original request or retry a write.
fn wait_for_text<T>(ready: impl Fn() -> bool, mut read: impl FnMut() -> Option<T>) -> Option<T> {
    for delay in [0, 5, 12, 20, 32, 50, 80] {
        if !ready() {
            return None;
        }
        if delay != 0 {
            sleep(Duration::from_millis(delay));
            if !ready() {
                return None;
            }
        }
        if let Some(value) = read() {
            return Some(value);
        }
    }
    None
}

fn edit(h: HWND, key: Option<&str>, body: &str, ready: impl Fn() -> bool) -> Option<()> {
    let text = payload(body);
    if !writable(h) || !ready() {
        return None;
    }
    let range = if let Some(key) = key {
        let key: Vec<_> = key.encode_utf16().collect();
        let (begin, end) = wait_for_text(&ready, || before(h, &key))?;
        if !ready() || before(h, &key) != Some((begin, end)) || !ready() {
            return None;
        }
        send(h, EM_SETSEL, begin, end as isize)?;
        (begin, end)
    } else {
        selection(h)?
    };
    if selection(h)? != range {
        return None;
    }
    if !writable(h) || !ready() {
        // Do not leave a trigger selected if a new key invalidated this request.
        if key.is_some() && selection(h) == Some(range) {
            send(h, EM_SETSEL, range.1, range.1 as isize);
        }
        return None;
    }
    send(h, EM_REPLACESEL, 1, text.as_ptr() as isize)?;
    Some(())
}

// Chromium can expose a contenteditable as a writable Group with no TextPattern.
// The nearest document owns the selection. Never infer the caret from Value.
unsafe fn verify_group(
    client: &IUIAutomation,
    field: &IUIAutomationElement,
    key: &str,
) -> windows::core::Result<bool> {
    let walker = client.RawViewWalker()?;
    let mut parent = field.clone();
    let pid = field.CurrentProcessId()?;
    // Ant Messenger 2.1.13 nests the editor fourteen levels deep.
    for _ in 0..24 {
        parent = walker.GetParentElement(&parent)?;
        if parent.CurrentProcessId()? != pid {
            return Ok(false);
        }
        if parent.CurrentControlType()? != UIA_DocumentControlTypeId {
            continue;
        }
        let doc = parent.GetCurrentPatternAs::<IUIAutomationTextPattern>(UIA_TextPatternId)?;
        let bounds = doc.RangeFromChild(field)?;
        let selections = doc.GetSelection()?;
        if selections.Length()? != 1 {
            return Ok(false);
        }
        let range = selections.GetElement(0)?;
        let start = TextPatternRangeEndpoint_Start;
        let end = TextPatternRangeEndpoint_End;
        if range.CompareEndpoints(start, &range, end)? != 0
            || range.CompareEndpoints(end, &bounds, end)? > 0
        {
            return Ok(false);
        }
        let len = key.len() as i32;
        if range.MoveEndpointByUnit(start, TextUnit_Character, -len)? != -len {
            return Ok(false);
        }
        let offset = range.CompareEndpoints(start, &bounds, start)?;
        // At the end of a paragraph Chromium may report the empty caret as
        // read-only. Require a writable range for the exact characters to delete.
        if offset < 0
            || bool::try_from(&range.GetAttributeValue(UIA_IsReadOnlyAttributeId)?).unwrap_or(true)
        {
            return Ok(false);
        }
        // Check the exact range before extending it to inspect a repeated prefix.
        if !range
            .GetText(len + 1)?
            .as_wide()
            .iter()
            .copied()
            .eq(key.encode_utf16())
        {
            return Ok(false);
        }
        if offset > 0
            && (range.MoveEndpointByUnit(start, TextUnit_Character, -1)? != -1
                || range.CompareEndpoints(start, &bounds, start)? < 0)
        {
            return Ok(false);
        }
        return Ok(matches_trigger(
            range.GetText(len + 16)?.as_wide(),
            key,
            offset > 0,
        ));
    }
    Ok(false)
}

// UI Automation can distinguish multiple input elements hosted by one HWND.
unsafe fn verify(
    client: &IUIAutomation,
    element: &IUIAutomationElement,
    key: Option<&str>,
) -> windows::core::Result<bool> {
    if element.CurrentIsPassword()?.as_bool()
        || !element.CurrentIsEnabled()?.as_bool()
        || !element.CurrentHasKeyboardFocus()?.as_bool()
    {
        return Ok(false);
    }
    let value = element.GetCurrentPatternAs::<IUIAutomationValuePattern>(UIA_ValuePatternId);
    if let Ok(ref v) = value {
        if v.CurrentIsReadOnly()?.as_bool() {
            return Ok(false);
        }
    }
    let text = match element.GetCurrentPatternAs::<IUIAutomationTextPattern>(UIA_TextPatternId) {
        Ok(text) => text,
        Err(_) => {
            if value.is_err() {
                return Ok(false);
            }
            let Some(key) = key else {
                return Ok(true);
            };
            if element.CurrentControlType()? != UIA_GroupControlTypeId {
                return Ok(false);
            }
            return verify_group(client, element, key);
        }
    };
    let selections = text.GetSelection()?;
    if selections.Length()? != 1 {
        return Ok(false);
    }
    let range = selections.GetElement(0)?;
    let readonly = range.GetAttributeValue(UIA_IsReadOnlyAttributeId)?;
    if bool::try_from(&readonly).unwrap_or(value.is_err()) {
        return Ok(false);
    }
    let Some(key) = key else {
        return Ok(true);
    };
    if range.CompareEndpoints(
        TextPatternRangeEndpoint_Start,
        &range,
        TextPatternRangeEndpoint_End,
    )? != 0
    {
        return Ok(false);
    }
    let len = key.len() as i32;
    // Include a preceding character to reject a longer run even after timeout.
    let moved =
        range.MoveEndpointByUnit(TextPatternRangeEndpoint_Start, TextUnit_Character, -len - 1)?;
    if moved != -len && moved != -len - 1 {
        return Ok(false);
    }
    let text = range.GetText(len + 16)?;
    Ok(matches_trigger(text.as_wide(), key, moved != -len))
}
fn matches_trigger(text: &[u16], key: &str, preceded: bool) -> bool {
    if text.len() >= key.len() + 16 {
        return false;
    }
    let Some(leading) = text.strip_suffix(&key.encode_utf16().collect::<Vec<_>>()[..]) else {
        return false;
    };
    if !preceded {
        leading.is_empty()
    } else {
        !leading.is_empty() && leading.last() != Some(&(key.as_bytes()[0] as u16))
    }
}

struct Com;
impl Drop for Com {
    fn drop(&mut self) {
        unsafe { CoUninitialize() }
    }
}
fn automation(
    key: Option<&str>,
    body: &str,
    ready: impl Fn() -> bool,
    original: Option<&IUIAutomationElement>,
) -> bool {
    unsafe {
        if CoInitializeEx(None, COINIT_MULTITHREADED).is_err() {
            return false;
        }
        let _com = Com;
        let Ok(client): windows::core::Result<IUIAutomation> =
            CoCreateInstance(&CUIAutomation, None, CLSCTX_INPROC_SERVER)
        else {
            return false;
        };
        let Ok(element) = client.GetFocusedElement() else {
            return false;
        };
        if !ready() {
            return false;
        }
        if let Some(old) = original {
            if !client
                .CompareElements(old, &element)
                .is_ok_and(|same| same.as_bool())
            {
                return false;
            }
        }
        let verified = || {
            verify(&client, &element, key)
                .unwrap_or(false)
                .then_some(())
        };
        let confirmed = if key.is_some() {
            wait_for_text(&ready, verified)
        } else {
            verified()
        };
        if confirmed.is_none() || !ready() {
            return false;
        }
        let Some(sequence) = copy_sequence(body) else {
            return false;
        };
        // Recheck both text and focus after clipboard work before sending any keys.
        let Ok(now) = client.GetFocusedElement() else {
            return false;
        };
        if !client
            .CompareElements(&element, &now)
            .is_ok_and(|same| same.as_bool())
            || !verify(&client, &now, key).unwrap_or(false)
            || !ready()
        {
            return false;
        }
        let mut keys = Vec::new();
        for _ in 0..key.map_or(0, str::len) {
            keys.push(stroke(VK_BACK, false));
            keys.push(stroke(VK_BACK, true));
        }
        keys.extend([
            stroke(VK_CONTROL, false),
            stroke(VK_V, false),
            stroke(VK_V, true),
            stroke(VK_CONTROL, true),
        ]);
        sequence == GetClipboardSequenceNumber()
            && ready()
            && SendInput(keys.len() as u32, keys.as_ptr(), size_of::<INPUT>() as i32)
                == keys.len() as u32
    }
}
// Loop prevention only. This is not a trust signal.
pub const INPUT_TAG: usize = 0x524e5354;
fn stroke(code: u16, up: bool) -> INPUT {
    unsafe {
        let mut input: INPUT = zeroed();
        input.r#type = INPUT_KEYBOARD;
        input.Anonymous.ki.wVk = code;
        input.Anonymous.ki.dwExtraInfo = INPUT_TAG;
        input.Anonymous.ki.dwFlags = if up { KEYEVENTF_KEYUP } else { 0 };
        input
    }
}

pub fn copy(body: &str) -> bool {
    copy_sequence(body).is_some()
}
fn copy_sequence(body: &str) -> Option<u32> {
    if body.is_empty() || body.contains('\0') {
        return None;
    }
    let text = payload(body);
    unsafe {
        // EmptyClipboard requires an owner. Never assign ownership to another app.
        let owner = CreateWindowExW(
            0,
            w!("STATIC"),
            null(),
            0,
            0,
            0,
            0,
            0,
            HWND_MESSAGE,
            null_mut(),
            null_mut(),
            null(),
        );
        if owner.is_null() {
            return None;
        }
        let ok = publish(owner, &text);
        DestroyWindow(owner);
        ok
    }
}
unsafe fn publish(owner: HWND, text: &[u16]) -> Option<u32> {
    const CF_UNICODETEXT: u32 = 13;
    let block = GlobalAlloc(GMEM_MOVEABLE, std::mem::size_of_val(text));
    if block.is_null() {
        return None;
    }
    let data = GlobalLock(block) as *mut u16;
    if data.is_null() {
        GlobalFree(block);
        return None;
    }
    copy_nonoverlapping(text.as_ptr(), data, text.len());
    GlobalUnlock(block);
    if OpenClipboard(owner) == 0 {
        sleep(Duration::from_millis(10));
        if OpenClipboard(owner) == 0 {
            GlobalFree(block);
            return None;
        }
    }
    let ok = EmptyClipboard() != 0 && !SetClipboardData(CF_UNICODETEXT, block).is_null();
    let closed = CloseClipboard() != 0;
    // On success the system owns this allocation.
    if !ok {
        GlobalFree(block);
        return None;
    }
    // CloseClipboard can add synthesized formats and advance the sequence.
    // Sample first, then check our unique owner so a concurrent writer cannot
    // become the baseline. The caller checks this sequence again before paste.
    let sequence = GetClipboardSequenceNumber();
    (closed && sequence != 0 && GetClipboardOwner() == owner).then_some(sequence)
}

#[cfg(test)]
mod tests {
    use super::*;
    use windows_sys::Win32::UI::Controls::{EM_SETPASSWORDCHAR, EM_SETREADONLY};

    #[test]
    #[ignore = "replaces the desktop clipboard; run explicitly in a test session"]
    fn clipboard_sequence_tracks_closed_publication() {
        let first = copy_sequence("ReplyNest test").unwrap();
        assert_eq!(first, unsafe { GetClipboardSequenceNumber() });
        let next = copy_sequence("ReplyNest other").unwrap();
        assert_ne!(next, first);
        assert_eq!(next, unsafe { GetClipboardSequenceNumber() });
    }

    #[test]
    fn delayed_commit_and_cancel() {
        let mut reads = 0;
        let result = wait_for_text(
            || true,
            || {
                reads += 1;
                (reads == 3).then_some(7)
            },
        );
        assert_eq!(result, Some(7));
        let valid = std::cell::Cell::new(true);
        let cancelled = wait_for_text(
            || valid.get(),
            || {
                assert!(valid.replace(false));
                None::<usize>
            },
        );
        assert_eq!(cancelled, None);
    }

    #[test]
    fn trigger_matches_only_complete_case_sensitive_runs() {
        let check = |s: &str, k: &str, prior| {
            matches_trigger(&s.encode_utf16().collect::<Vec<_>>(), k, prior)
        };
        assert!(check("+++01", "+++01", false));
        assert!(check("前+++01", "+++01", true));
        assert!(check("\u{1f642}:Tk", ":Tk", true));
        assert!(!check("+++01", "+++01", true));
        assert!(!check("9+++01", "+++01", false));
        assert!(!check("++++01", "+++01", true));
        assert!(!check("::Tk", ":Tk", true));
        assert!(!check(":tk", ":Tk", false));
        assert!(!check("++01", "+++01", false));
        assert!(!check("+++01x", "+++01", true));
        assert!(!check("0123456789abcdef:Tk", ":Tk", true));
    }

    #[test]
    fn every_paste_keystroke_is_tagged() {
        for vk in [VK_BACK, VK_CONTROL, VK_V] {
            for up in [true, false] {
                assert_eq!(
                    unsafe { stroke(vk, up).Anonymous.ki.dwExtraInfo },
                    INPUT_TAG
                );
            }
        }
    }

    #[test]
    fn hidden_edit_checks_selection_case_password_and_multiline() {
        unsafe {
            // This EDIT never takes focus, sends input or accesses the clipboard.
            let h = CreateWindowExW(
                0,
                w!("EDIT"),
                w!("前:Tk後"),
                WS_POPUP | ES_MULTILINE as u32,
                0,
                0,
                300,
                100,
                null_mut(),
                null_mut(),
                null_mut(),
                null(),
            );
            assert!(!h.is_null());
            let contents = || {
                let mut text = [0u16; 128];
                let n = send(h, WM_GETTEXT, text.len(), text.as_mut_ptr() as isize).unwrap();
                String::from_utf16(&text[..n]).unwrap()
            };
            send(h, EM_SETSEL, 1, 4).unwrap();
            assert_eq!(edit(h, Some(":Tk"), "wrong", || true), None);
            send(h, EM_SETSEL, 4, 4).unwrap();
            assert_eq!(edit(h, Some(":tk"), "wrong", || true), None);
            assert_eq!(edit(h, Some(":Tk"), "wrong", || false), None);
            assert_eq!(
                edit(h, Some(":Tk"), "wrong", || selection(h) != Some((1, 4))),
                None
            );
            assert_eq!(selection(h), Some((4, 4)));
            send(h, EM_SETREADONLY, 1, 0).unwrap();
            assert_eq!(edit(h, None, "wrong", || true), None);
            send(h, EM_SETREADONLY, 0, 0).unwrap();
            assert_eq!(contents(), "前:Tk後");
            assert_eq!(
                edit(h, Some(":Tk"), "句，點！\n二\r\n三", || true),
                Some(())
            );
            assert_eq!(contents(), "前句，點！\r\n二\r\n三後");
            send(h, EM_SETSEL, 0, 1).unwrap();
            assert_eq!(edit(h, None, "新", || true), Some(()));
            assert_eq!(contents(), "新句，點！\r\n二\r\n三後");
            send(h, WM_SETTEXT, 0, w!("前+++01後") as isize).unwrap();
            send(h, EM_SETSEL, 6, 6).unwrap();
            assert_eq!(edit(h, Some("++01"), "wrong", || true), None);
            assert_eq!(edit(h, Some("+++01"), "ok", || true), Some(()));
            assert_eq!(contents(), "前ok後");
            DestroyWindow(h);

            let h = CreateWindowExW(
                0,
                w!("EDIT"),
                w!(":Tk"),
                WS_POPUP,
                0,
                0,
                300,
                100,
                null_mut(),
                null_mut(),
                null_mut(),
                null(),
            );
            assert!(!h.is_null());
            send(h, EM_SETPASSWORDCHAR, 42, 0).unwrap();
            assert_eq!(edit(h, None, "wrong", || true), None);
            DestroyWindow(h);
        }
    }
}
