use std::path::{Path, PathBuf};

use super::{Emulator, Text, home};

pub struct DeSmuME;

impl Emulator for DeSmuME {
    fn name(&self) -> &'static str {
        "DeSmuME"
    }

    fn is_process(&self, process_name: &str) -> bool {
        process_name.to_ascii_lowercase().contains("desmume")
    }

    // After the ROM is unloaded DeSmuME still keeps the save file open.
    fn releases_save_on_close(&self) -> bool {
        false
    }

    fn looks_like(&self, save: &Path) -> bool {
        save.extension().is_some_and(|e| e.eq_ignore_ascii_case("dsv"))
    }

    fn close_game(&self) -> Text {
        Text { zh: "在 DeSmuME 里“文件 → 关闭 ROM”（或退出 DeSmuME）", en: "choose File → Close ROM in DeSmuME (or quit it)" }
    }

    /// The .dsv files under ~/Library/Application Support/DeSmuME.
    fn find_saves(&self) -> Vec<PathBuf> {
        let Some(root) = home().map(|h| h.join("Library/Application Support/DeSmuME")) else { return Vec::new() };
        let mut found = Vec::new();
        let mut stack = vec![root];
        while let Some(dir) = stack.pop() {
            let Ok(entries) = std::fs::read_dir(&dir) else { continue };
            for entry in entries.flatten() {
                let path = entry.path();
                if path.is_dir() {
                    stack.push(path);
                } else if self.looks_like(&path) {
                    found.push(path);
                }
            }
        }
        found
    }
}
