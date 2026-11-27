use std::path::{Path, PathBuf};

use super::{Emulator, Text, home};

pub struct MGBA;

impl Emulator for MGBA {
    fn name(&self) -> &'static str {
        "mGBA"
    }

    fn is_process(&self, process_name: &str) -> bool {
        process_name.eq_ignore_ascii_case("mGBA")
    }

    // mGBA releases the save file as soon as the game is closed.
    fn releases_save_on_close(&self) -> bool {
        true
    }

    fn looks_like(&self, save: &Path) -> bool {
        save.extension().is_some_and(|e| e.eq_ignore_ascii_case("sav"))
    }

    fn close_game(&self) -> Text {
        Text { zh: "在 mGBA 里关闭游戏（或退出 mGBA）", en: "close the game in mGBA (or quit mGBA)" }
    }

    fn after_reopen(&self) -> Option<Text> {
        Some(Text {
            zh: "改完重新打开游戏时，从游戏里的存档继续，不要读即时存档。",
            en: "When you reopen the game, continue from the in-game save, not a save state.",
        })
    }

    /// Saves for the games mGBA played recently (the [mru] of ~/.config/mgba/qt.ini):
    /// by default next to the ROM with the same name and a .sav extension; if a save folder is set
    /// (savegamePath in config.ini), they are there.
    fn find_saves(&self) -> Vec<PathBuf> {
        let Some(home) = home() else { return Vec::new() };
        let mut result: Vec<PathBuf> = Vec::new();
        for dir in [home.join(".config/mgba"), home.join("Library/Application Support/mGBA")] {
            let Ok(qt) = std::fs::read_to_string(dir.join("qt.ini")) else { continue };
            let save_dir = std::fs::read_to_string(dir.join("config.ini")).ok().and_then(|cfg| {
                cfg.lines()
                    .map(str::trim)
                    .find_map(|l| l.strip_prefix("savegamePath=").map(str::to_string))
                    .filter(|s| !s.trim().is_empty())
            });
            let mut in_mru = false;
            for raw in qt.lines() {
                let line = raw.trim();
                if line.starts_with('[') {
                    in_mru = line == "[mru]";
                    continue;
                }
                let Some((_, value)) = line.split_once('=') else { continue };
                if !in_mru {
                    continue;
                }
                let rom = PathBuf::from(decode_qt_ini(value));
                let Some(stem) = rom.file_stem() else { continue };
                let name = format!("{}.sav", stem.to_string_lossy());
                let sav = match &save_dir {
                    Some(d) => PathBuf::from(d).join(&name),
                    None => rom.parent().unwrap_or(Path::new("")).join(&name),
                };
                if sav.is_file() && !result.contains(&sav) {
                    result.push(sav);
                }
            }
        }
        result
    }
}

/// Qt's ini writes non-ASCII characters as \xHHHH (one UTF-16 unit) and quotes values containing spaces etc.
fn decode_qt_ini(value: &str) -> String {
    let v = value.trim();
    let v = v.strip_prefix('"').and_then(|s| s.strip_suffix('"')).unwrap_or(v);
    let mut out: Vec<u16> = Vec::with_capacity(v.len());
    let mut chars = v.chars().peekable();
    while let Some(c) = chars.next() {
        if c != '\\' {
            let mut buf = [0u16; 2];
            out.extend_from_slice(c.encode_utf16(&mut buf));
            continue;
        }
        match chars.next() {
            None => out.push(u16::from(b'\\')),
            Some('x') => {
                let mut code = 0u16;
                let mut digits = 0;
                while digits < 4 {
                    match chars.peek().and_then(|d| d.to_digit(16)) {
                        Some(d) => {
                            code = code * 16 + d as u16;
                            chars.next();
                            digits += 1;
                        }
                        None => break,
                    }
                }
                out.push(code);
            }
            Some(other) => {
                let mapped = match other {
                    'n' => '\n',
                    't' => '\t',
                    'r' => '\r',
                    o => o,
                };
                let mut buf = [0u16; 2];
                out.extend_from_slice(mapped.encode_utf16(&mut buf));
            }
        }
    }
    String::from_utf16_lossy(&out)
}

#[cfg(test)]
mod tests {
    use super::decode_qt_ini;

    #[test]
    fn decodes_quotes_and_utf16_escapes() {
        assert_eq!(decode_qt_ini(r#""/Users/a b/\x6f22\x9ed1.gba""#), "/Users/a b/漢黑.gba");
        assert_eq!(decode_qt_ini("/plain/path.gba"), "/plain/path.gba");
        assert_eq!(decode_qt_ini(r"a\tb\nc"), "a\tb\nc");
    }
}
