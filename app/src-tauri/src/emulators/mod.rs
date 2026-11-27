//! Optional emulator support.
//!
//! The editor itself never depends on an emulator: any save file opens and saves. What an emulator adds is
//! convenience only: finding its saves for the home page, and warning before a save that a running game
//! would overwrite. Everything specific to one emulator lives in its own file in this folder.
//!
//! To support another emulator: add a file with a unit struct that implements [`Emulator`], and list it in [`all`].
//! Nothing else needs to change; the frontend only talks to the two commands in this module.

mod desmume;
mod mgba;

use std::collections::HashSet;
use std::ffi::{CString, c_char, c_int, c_void};
use std::os::unix::ffi::OsStrExt;
use std::path::{Path, PathBuf};
use std::time::Duration;

use serde::Serialize;
use sysinfo::{Pid, ProcessesToUpdate, System};

/// A text in both UI languages. This layer doesn't know the UI language, so the frontend picks one.
#[derive(Serialize, Clone, Copy, Debug, PartialEq)]
pub struct Text {
    pub zh: &'static str,
    pub en: &'static str,
}

pub trait Emulator: Sync {
    fn name(&self) -> &'static str;

    /// Whether a running process, identified by its name, is this emulator.
    fn is_process(&self, process_name: &str) -> bool;

    /// Whether the emulator lets go of the save file once the game is closed.
    /// If so, a save file it has open means a game is running. If not (DeSmuME keeps it open after the ROM is unloaded),
    /// the emulator must also be busy (high CPU use) to count as running a game.
    fn releases_save_on_close(&self) -> bool;

    /// Saves this emulator has used, for the home page. Empty when it can't tell.
    fn find_saves(&self) -> Vec<PathBuf> {
        Vec::new()
    }

    /// Whether a path looks like one of this emulator's saves (by extension).
    /// Breaks ties when several emulators run and none holds the save.
    fn looks_like(&self, _save: &Path) -> bool {
        false
    }

    /// How to close the game in this emulator, as a clause that fits "…, but {close_game} before saving".
    fn close_game(&self) -> Text;

    /// Extra advice for when the game is reopened.
    fn after_reopen(&self) -> Option<Text> {
        None
    }
}

/// The emulators PKHeXtra knows about.
fn all() -> &'static [&'static dyn Emulator] {
    &[&desmume::DeSmuME, &mgba::MGBA]
}

/// More than 10% of one core counts as "running a game". Emulation uses far more; when paused or unloaded it is near 0.
const BUSY_PERCENT: f32 = 10.0;

#[derive(Serialize, Default, Debug, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct Status {
    /// The emulator that was chosen; absent when none is running.
    pub name: Option<&'static str>,
    pub running: bool,
    /// The emulator has this file open. Some emulators don't release it after the game is closed, so this alone isn't always enough.
    pub holds_this_save: bool,
    /// The emulator is running a game (high CPU use).
    pub busy: bool,
    /// A game is running with this save; saving now would be overwritten by the emulator.
    pub playing_this_save: bool,
    pub close_game: Option<Text>,
    pub after_reopen: Option<Text>,
}

fn is_playing(releases_save_on_close: bool, running: bool, holds: bool, busy: bool, files_known: bool) -> bool {
    running
        && if releases_save_on_close {
            holds || (!files_known && busy)
        } else {
            busy && (holds || !files_known)
        }
}

unsafe extern "C" {
    /// libproc.h (part of libSystem): the IDs of processes that have `path` open. With a null buffer it only returns the size needed.
    fn proc_listpidspath(
        proc_type: u32,
        typeinfo: u32,
        path: *const c_char,
        pathflags: u32,
        buffer: *mut c_void,
        buffersize: c_int,
    ) -> c_int;
}

const PROC_ALL_PIDS: u32 = 1;

/// Process IDs that have `path` open, or `None` if that can't be found out.
/// The kernel matches the file itself, so symlinks (/tmp → /private/tmp) and Unicode forms don't matter.
fn pids_with_open(path: &Path) -> Option<HashSet<u32>> {
    if !path.exists() {
        return Some(HashSet::new());
    }
    let c_path = CString::new(path.as_os_str().as_bytes()).ok()?;
    // SAFETY: c_path is a valid C string; a null buffer with size 0 asks only for the size needed.
    let needed = unsafe { proc_listpidspath(PROC_ALL_PIDS, 0, c_path.as_ptr(), 0, std::ptr::null_mut(), 0) };
    match needed {
        n if n < 0 => return None,
        0 => return Some(HashSet::new()),
        _ => {}
    }
    // Some slack: a process may open the file between the two calls.
    let mut pids = vec![0u32; needed as usize / size_of::<u32>() + 16];
    // SAFETY: the buffer is valid for `buffersize` bytes.
    let written = unsafe {
        proc_listpidspath(PROC_ALL_PIDS, 0, c_path.as_ptr(), 0, pids.as_mut_ptr().cast(), (pids.len() * size_of::<u32>()) as c_int)
    };
    if written < 0 {
        return None;
    }
    pids.truncate(written as usize / size_of::<u32>());
    Some(pids.into_iter().filter(|&p| p != 0).collect())
}

/// Decides whether one of the known emulators is running a game with `save`.
/// It looks at running processes by name, at which of them have the file open, and at their CPU use.
/// This is a heuristic; the backend's file-changed check is the emulator-independent safety net.
pub fn check(save: Option<&Path>, sample: Duration) -> Status {
    // If the process list can't be read, behave as if no emulator is running.
    let Ok(mut sys) = System::new() else { return Status::default() };
    sys.refresh_processes(ProcessesToUpdate::All, true);

    let mut groups: Vec<(&dyn Emulator, Vec<Pid>)> = Vec::new();
    for (pid, process) in sys.processes() {
        let name = process.name().to_string_lossy();
        if let Some(emu) = all().iter().copied().find(|e| e.is_process(&name)) {
            match groups.iter_mut().find(|(e, _)| e.name() == emu.name()) {
                Some((_, pids)) => pids.push(*pid),
                None => groups.push((emu, vec![*pid])),
            }
        }
    }
    if groups.is_empty() {
        return Status::default();
    }

    let holders = save.and_then(pids_with_open);
    let files_known = save.is_none() || holders.is_some();
    let holds = |pids: &[Pid]| holders.as_ref().is_some_and(|h| pids.iter().any(|p| h.contains(&p.as_u32())));

    // With several emulators open, prefer the one holding this save; if none holds it, the one whose saves look like this file.
    let chosen = groups
        .iter()
        .find(|(_, pids)| holds(pids))
        .or_else(|| groups.iter().find(|(e, _)| save.is_some_and(|s| e.looks_like(s))))
        .unwrap_or(&groups[0]);
    let (emu, pids) = (chosen.0, chosen.1.as_slice());

    // CPU use needs two samples apart.
    std::thread::sleep(sample);
    sys.refresh_processes(ProcessesToUpdate::Some(pids), true);
    let cpu: f32 = pids.iter().filter_map(|p| sys.process(*p)).map(|p| p.cpu_usage()).sum();
    let busy = cpu >= BUSY_PERCENT;

    let holds_this_save = holds(pids);
    Status {
        name: Some(emu.name()),
        running: true,
        holds_this_save,
        busy,
        playing_this_save: save.is_some() && is_playing(emu.releases_save_on_close(), true, holds_this_save, busy, files_known),
        close_game: Some(emu.close_game()),
        after_reopen: emu.after_reopen(),
    }
}

#[derive(Serialize)]
pub struct FoundSave {
    pub path: String,
    pub emulator: &'static str,
}

/// Saves the known emulators have used, newest first, without duplicates.
pub fn find_saves() -> Vec<FoundSave> {
    let mut found: Vec<(PathBuf, &'static str)> = Vec::new();
    for emu in all() {
        for path in emu.find_saves() {
            if !found.iter().any(|(p, _)| *p == path) {
                found.push((path, emu.name()));
            }
        }
    }
    found.sort_by_key(|(p, _)| std::cmp::Reverse(std::fs::metadata(p).and_then(|m| m.modified()).ok()));
    found
        .into_iter()
        .filter_map(|(p, emulator)| Some(FoundSave { path: p.to_str()?.to_string(), emulator }))
        .collect()
}

/// The user's home folder. Read from HOME so tests can point it at a temp folder.
pub(crate) fn home() -> Option<PathBuf> {
    std::env::var_os("HOME").map(PathBuf::from)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn emulator_that_releases_the_save_is_playing_when_it_holds_the_file() {
        assert!(is_playing(true, true, true, false, true));
        assert!(!is_playing(true, true, false, true, true));
        // If open files can't be listed, fall back to CPU use.
        assert!(is_playing(true, true, false, true, false));
        assert!(!is_playing(true, false, true, true, true));
    }

    #[test]
    fn emulator_that_keeps_the_save_needs_to_be_busy_too() {
        // DeSmuME keeps the file open after the ROM is unloaded, so holding it alone doesn't mean a game is running.
        assert!(!is_playing(false, true, true, false, true));
        assert!(is_playing(false, true, true, true, true));
        assert!(is_playing(false, true, false, true, false));
        assert!(!is_playing(false, true, false, true, true));
    }

    #[test]
    fn unrelated_processes_are_not_emulators() {
        assert!(all().iter().all(|e| !e.is_process("cargo") && !e.is_process("")));
    }

    #[test]
    fn finds_the_process_that_has_a_file_open() {
        let dir = std::env::temp_dir().join(format!("pkhextra-test-{}", std::process::id()));
        std::fs::create_dir_all(&dir).unwrap();
        let path = dir.join("held.sav");
        let file = std::fs::File::create(&path).unwrap();
        let me = std::process::id();

        assert!(pids_with_open(&path).unwrap().contains(&me));
        // The kernel matches the file itself, so the /private alias of /var/folders finds it too.
        let aliased = Path::new("/private").join(path.strip_prefix("/").unwrap());
        assert!(pids_with_open(&aliased).unwrap().contains(&me));

        drop(file);
        assert!(!pids_with_open(&path).unwrap().contains(&me));
        // A file that doesn't exist is held by no one.
        assert_eq!(pids_with_open(&dir.join("missing.sav")), Some(HashSet::new()));
        std::fs::remove_dir_all(&dir).ok();
    }

    /// Manual check against whatever emulators are running right now: `cargo test --lib -- --ignored --nocapture`.
    #[test]
    #[ignore]
    fn prints_the_status_of_running_emulators() {
        println!("{:#?}", check(None, Duration::from_millis(500)));
        println!("{} saves found", find_saves().len());
    }
}
