use std::{fs, path::Path};

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct Trigger {
    symbol: u8,
    count: u8,
    legacy: bool,
}

impl Default for Trigger {
    fn default() -> Self {
        Self {
            symbol: b'+',
            count: 2,
            legacy: true,
        }
    }
}

pub fn symbol(c: u8) -> bool {
    b"+;:!#$%&*=?@^~|/\\\x60".contains(&c)
}

pub fn code(c: u8) -> bool {
    c.is_ascii_alphanumeric() || matches!(c, b'_' | b'-')
}

fn prefix(s: &[u8]) -> bool {
    (1..=3).contains(&s.len())
        && symbol(s[0])
        && (s[0] != b':' || s.len() == 1)
        && s.iter().all(|&c| c == s[0])
}

pub fn valid_key(key: &str) -> bool {
    let bytes = key.as_bytes();
    let n = bytes.iter().position(|&c| code(c)).unwrap_or(bytes.len());
    prefix(&bytes[..n])
        && (1..=32).contains(&(bytes.len() - n))
        && bytes[n..].iter().copied().all(code)
}

impl Trigger {
    pub fn read(file: &Path) -> Self {
        fs::read_to_string(file)
            .ok()
            .and_then(|s| Self::parse(&s))
            .unwrap_or_default()
    }
    fn parse(s: &str) -> Option<Self> {
        let mut lines = s.lines();
        let p = lines.next()?.as_bytes();
        let legacy = match lines.next()? {
            "1" => true,
            "0" => false,
            _ => return None,
        };
        if lines.next().is_some() || !prefix(p) {
            return None;
        }
        Some(Self {
            symbol: p[0],
            count: p.len() as u8,
            legacy,
        })
    }
    pub fn display(self, canonical: &str) -> String {
        char::from(self.symbol)
            .to_string()
            .repeat(self.count as usize)
            + &canonical[1..]
    }
    pub fn required(self, c: u8) -> Option<u8> {
        if c == self.symbol {
            Some(self.count)
        } else if self.legacy && c == b':' {
            Some(1)
        } else {
            None
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn settings() {
        let default = Trigger::default();
        assert_eq!(default.display(":01"), "++01");
        assert_eq!(default.required(b':'), Some(1));
        let pad = Trigger::parse("+++\r\n0\r\n").unwrap();
        assert_eq!(pad.required(b':'), None);
        assert_eq!(pad.display(":Tk"), "+++Tk");
        assert_eq!(Trigger::parse(":\n0").unwrap().required(b':'), Some(1));
        for s in [
            "",
            "\n1",
            "++++\n1",
            "::\n1",
            "+;\n0",
            "a\n1",
            "++\n2",
            "++\n1\n\n",
            "++\n0\n1",
        ] {
            assert_eq!(Trigger::parse(s), None);
        }
    }
    #[test]
    fn replacement_bounds() {
        for key in ["+++01", ";;a_B-2", ":Tk", "!!x", "\x60a"] {
            assert!(valid_key(key));
        }
        for key in ["", "1", ":", "::01", "+:1", "++++1", "++1+", "++字", "＋1"] {
            assert!(!valid_key(key));
        }
        assert!(valid_key(&format!("+++{}", "x".repeat(32))));
        assert!(!valid_key(&format!("+{}", "x".repeat(33))));
    }
}
