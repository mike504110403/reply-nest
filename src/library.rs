use std::{collections::BTreeMap, fs, io::ErrorKind, path::Path};
#[derive(Debug, Clone)]
pub struct Phrase {
    pub key: String,
    pub display: String,
    pub title: String,
    pub body: String,
}
#[derive(Default)]
struct Node {
    children: BTreeMap<u8, usize>,
    hit: Option<usize>,
}
pub struct Library {
    pub rows: Vec<Phrase>,
    pub trigger: crate::trigger::Trigger,
    nodes: Vec<Node>,
}
type Result<T> = std::result::Result<T, ()>;
impl Library {
    pub fn empty() -> Self {
        Self {
            rows: vec![],
            trigger: Default::default(),
            nodes: vec![Node::default()],
        }
    }
    pub fn read(path: &Path) -> Result<Self> {
        let mut lib = match fs::read_to_string(path) {
            Ok(s) => Self::parse(&s),
            Err(e) if e.kind() == ErrorKind::NotFound => Ok(Self::empty()),
            Err(_) => Err(()),
        }?;
        lib.trigger = crate::trigger::Trigger::read(&path.with_file_name("trigger.txt"));
        for row in &mut lib.rows {
            row.display = lib.trigger.display(&row.key);
        }
        Ok(lib)
    }
    fn parse(s: &str) -> Result<Self> {
        let mut lib = Self::empty();
        let mut lines = s.trim_start_matches('\u{feff}').lines().peekable();
        let pins = match lines.next().ok_or(())? {
            "# ReplyNest v1" => 0,
            h => h
                .strip_prefix("# ReplyNest v1 pinned=")
                .ok_or(())?
                .parse::<usize>()
                .map_err(|_| ())?,
        };
        match lines.next() {
            Some("matches: []") if pins == 0 && lines.next().is_none() => return Ok(lib),
            Some("matches:") => {}
            _ => return Err(()),
        }
        let field = |s: &str, p: &str| -> Result<String> {
            let val: String = serde_json::from_str(s.strip_prefix(p).ok_or(())?).map_err(|_| ())?;
            if val.trim().is_empty() || val.contains('\0') {
                return Err(());
            }
            Ok(val)
        };
        let mut mode = None;
        while let Some(line) = lines.next() {
            let key = field(line, "  - trigger: ")?;
            let title = field(lines.next().ok_or(())?, "    label: ")?;
            let body = field(lines.next().ok_or(())?, "    replace: ")?;
            let explicit = lines.next_if_eq(&"    force_mode: clipboard").is_some();
            if mode.replace(explicit).is_some_and(|prev| prev != explicit) {
                return Err(());
            }
            let code = key.strip_prefix(':').ok_or(())?;
            if !(1..=32).contains(&code.len()) || !code.bytes().all(crate::trigger::code) {
                return Err(());
            }
            let mut n = 0;
            for c in code.bytes() {
                if lib.nodes[n].hit.is_some() {
                    return Err(());
                }
                let next = lib.nodes.len();
                n = *lib.nodes[n].children.entry(c).or_insert(next);
                if n == next {
                    lib.nodes.push(Node::default())
                }
            }
            if !lib.nodes[n].children.is_empty() || lib.nodes[n].hit.is_some() {
                return Err(());
            }
            lib.nodes[n].hit = Some(lib.rows.len());
            lib.rows.push(Phrase {
                key,
                title,
                body,
                display: String::new(),
            });
        }
        if pins > lib.rows.len() || lib.rows.is_empty() {
            return Err(());
        }
        Ok(lib)
    }
    pub fn step(&self, n: usize, c: u8) -> Option<(usize, Option<usize>)> {
        let child = *self.nodes.get(n)?.children.get(&c)?;
        Some((child, self.nodes[child].hit))
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    fn fixture(keys: &[&str]) -> String {
        let mut s = "# ReplyNest v1 pinned=1\nmatches:\n".to_owned();
        for k in keys {
            s+=&format!("  - trigger: \":{k}\"\n    label: \"中文\"\n    replace: \"a\\r\\nb\\u0027\"\n    force_mode: clipboard\n");
        }
        s
    }
    #[test]
    fn exact_case() {
        let lib = Library::parse(&fixture(&["tk", "Tk", "TK"])).unwrap();
        assert_eq!(lib.rows[0].body, "a\r\nb'");
        for (i, r) in lib.rows.iter().enumerate() {
            let mut step = (0, None);
            for c in r.key.bytes().skip(1) {
                step = lib.step(step.0, c).unwrap()
            }
            assert_eq!(step.1, Some(i))
        }
    }
    #[test]
    fn invalid() {
        for keys in [["a", "ab"], ["ab", "a"], ["a", "a"], ["a", "?"]] {
            assert!(Library::parse(&fixture(&keys)).is_err())
        }
        assert!(Library::parse("# ReplyNest v1\nmatches:\n  - trigger: \":a\"").is_err());
    }
    #[test]
    fn legacy() {
        assert!(
            Library::parse(&fixture(&["a"]).replace("    force_mode: clipboard\n", "")).is_ok()
        );
        assert!(Library::parse("# ReplyNest v1\nmatches: []\n").is_ok())
    }
}
