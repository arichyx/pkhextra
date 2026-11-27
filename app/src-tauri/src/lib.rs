//! A thin layer: starts the C# backend process (pkhex-sidecar) and forwards the frontend's requests to it as JSON lines.
//! All save logic lives on the C# side (PKHeX.Core). The one thing done here besides bridging is optional emulator
//! support (see `emulators`), because that is host/OS work that needs nothing from PKHeX.

mod emulators;

use std::collections::HashMap;
use std::io::{BufRead, BufReader, Write};
use std::path::PathBuf;
use std::process::{Child, ChildStdin, Command, Stdio};
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::{Arc, Mutex};

use serde_json::{Value, json};
use tauri::{AppHandle, Emitter, Manager, RunEvent, WindowEvent};
use tokio::sync::oneshot;

type Pending = Arc<Mutex<HashMap<u64, oneshot::Sender<Value>>>>;

struct Sidecar {
    child: Child,
    stdin: ChildStdin,
    pending: Pending,
    alive: Arc<AtomicBool>,
    /// Swapped on purpose (the dev build switching to a new backend): don't notify the frontend on exit
    retired: Arc<AtomicBool>,
    /// Dev: the file PKHEX_SIDECAR actually pointed to at startup
    dev_target: Option<PathBuf>,
}

#[derive(Default)]
struct Bridge {
    sidecar: Mutex<Option<Sidecar>>,
    next_id: AtomicU64,
    /// Whether the save has unsaved changes (carried by every response). Used to block quitting.
    dirty: Arc<AtomicBool>,
    /// The user confirmed "quit without saving".
    force_quit: AtomicBool,
}

/// Dev: the file PKHEX_SIDECAR points to now (`just sidecar` moves the current link to the new folder after building a new backend).
fn dev_target() -> Option<PathBuf> {
    std::env::var("PKHEX_SIDECAR").ok().map(|p| std::fs::canonicalize(&p).unwrap_or_else(|_| PathBuf::from(p)))
}

/// Finds the backend process: in dev, PKHEX_SIDECAR can point to a .dll or an executable;
/// once packaged it sits next to the main program (Contents/MacOS/pkhex-sidecar).
fn sidecar_command() -> Result<Command, String> {
    if let Some(path) = dev_target() {
        let path = path.to_string_lossy().into_owned(); // use the real path so the old process is unaffected when swapping to a new build
        if path.ends_with(".dll") {
            let mut cmd = Command::new("dotnet");
            cmd.arg(path);
            return Ok(cmd);
        }
        return Ok(Command::new(path));
    }
    let exe = std::env::current_exe().map_err(|e| e.to_string())?;
    let dir = exe.parent().ok_or("Cannot find the program folder")?;
    let path: PathBuf = dir.join("pkhex-sidecar");
    if !path.exists() {
        return Err(format!("Cannot find the backend process: {}", path.display()));
    }
    Ok(Command::new(path))
}

fn spawn(app: &AppHandle, dirty: Arc<AtomicBool>) -> Result<Sidecar, String> {
    let mut child = sidecar_command()?
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::inherit())
        .spawn()
        .map_err(|e| format!("Failed to start the backend process: {e}"))?;
    let stdin = child.stdin.take().ok_or("no stdin")?;
    let stdout = child.stdout.take().ok_or("no stdout")?;
    let pending: Pending = Arc::default();
    let alive = Arc::new(AtomicBool::new(true));
    let retired = Arc::new(AtomicBool::new(false));

    let (p, a, r, app) = (pending.clone(), alive.clone(), retired.clone(), app.clone());
    std::thread::spawn(move || {
        for line in BufReader::new(stdout).lines() {
            let Ok(line) = line else { break };
            let Ok(msg) = serde_json::from_str::<Value>(&line) else {
                eprintln!("[sidecar] unrecognized output: {line}");
                continue;
            };
            if let Some(d) = msg.get("dirty").and_then(Value::as_bool)
                && !r.load(Ordering::SeqCst)
            {
                dirty.store(d, Ordering::SeqCst);
            }
            let Some(id) = msg.get("id").and_then(Value::as_u64) else { continue };
            if let Some(tx) = p.lock().unwrap().remove(&id) {
                let _ = tx.send(msg);
            }
        }
        // The process is gone: fail every pending request
        a.store(false, Ordering::SeqCst);
        for (_, tx) in p.lock().unwrap().drain() {
            let _ = tx.send(json!({ "error": { "message": "The backend process exited unexpectedly" } }));
        }
        if !r.load(Ordering::SeqCst) {
            dirty.store(false, Ordering::SeqCst);
            let _ = app.emit("sidecar-exit", ());
        }
    });

    Ok(Sidecar { child, stdin, pending, alive, retired, dev_target: dev_target() })
}

/// The frontend's only entry point: rpc("open", {path}). Returns the response as is: {result | error, dirty}.
#[tauri::command]
async fn rpc(app: AppHandle, bridge: tauri::State<'_, Bridge>, method: String, params: Option<Value>) -> Result<Value, String> {
    let id = bridge.next_id.fetch_add(1, Ordering::SeqCst) + 1;
    let (tx, rx) = oneshot::channel();
    {
        let mut guard = bridge.sidecar.lock().unwrap();
        // A new backend was built in dev: switch to it when a save is opened (there are no unsaved changes then)
        let outdated = method == "open" && guard.as_ref().is_some_and(|s| s.dev_target.is_some() && s.dev_target != dev_target());
        if outdated || guard.as_ref().is_none_or(|s| !s.alive.load(Ordering::SeqCst)) {
            if let Some(mut old) = guard.take() {
                old.retired.store(true, Ordering::SeqCst);
                let _ = old.child.kill();
                let _ = old.child.wait();
            }
            *guard = Some(spawn(&app, bridge.dirty.clone())?);
        }
        let sc = guard.as_mut().unwrap();
        sc.pending.lock().unwrap().insert(id, tx);
        let line = json!({ "id": id, "method": method, "params": params.unwrap_or(json!({})) }).to_string();
        if let Err(e) = writeln!(sc.stdin, "{line}").and_then(|_| sc.stdin.flush()) {
            sc.pending.lock().unwrap().remove(&id);
            return Err(format!("Failed to send the request: {e}"));
        }
    }
    rx.await.map_err(|_| "The backend process did not respond".to_string())
}

/// Whether a known emulator is running a game with this save (see the `emulators` module).
/// Samples CPU use for `sample_ms` (500 by default), so it runs off the async runtime's threads.
#[tauri::command]
async fn emulator_status(save_path: Option<String>, sample_ms: Option<u64>) -> Result<emulators::Status, String> {
    tauri::async_runtime::spawn_blocking(move || {
        emulators::check(save_path.as_deref().map(std::path::Path::new), std::time::Duration::from_millis(sample_ms.unwrap_or(500)))
    })
    .await
    .map_err(|e| e.to_string())
}

/// Saves the known emulators have used, for the home page.
#[tauri::command]
async fn find_emulator_saves() -> Result<Vec<emulators::FoundSave>, String> {
    tauri::async_runtime::spawn_blocking(emulators::find_saves).await.map_err(|e| e.to_string())
}

/// Lets the frontend display images in this folder (the sprite folder).
#[tauri::command]
fn allow_asset_dir(app: AppHandle, path: String) -> Result<(), String> {
    app.asset_protocol_scope().allow_directory(&path, true).map_err(|e| e.to_string())
}

/// The user confirmed: quit without saving.
#[tauri::command]
fn force_quit(app: AppHandle, bridge: tauri::State<'_, Bridge>) {
    bridge.force_quit.store(true, Ordering::SeqCst);
    app.exit(0);
}

/// Debug: the frontend prints information to the terminal.
#[cfg(debug_assertions)]
#[tauri::command]
fn debug_log(msg: String) {
    eprintln!("[ui] {msg}");
}

/// Debug: whenever the JS file PKHEX_EVAL_FILE points to changes, run it in the page once (debug builds only).
#[cfg(debug_assertions)]
fn watch_eval_file(app: AppHandle) {
    let Ok(path) = std::env::var("PKHEX_EVAL_FILE") else { return };
    std::thread::spawn(move || {
        let mut last = None;
        loop {
            std::thread::sleep(std::time::Duration::from_millis(250));
            let Ok(meta) = std::fs::metadata(&path) else { continue };
            let Ok(modified) = meta.modified() else { continue };
            if last == Some(modified) {
                continue;
            }
            last = Some(modified);
            if let (Ok(js), Some(w)) = (std::fs::read_to_string(&path), app.get_webview_window("main")) {
                let _ = w.eval(&js);
            }
        }
    });
}

fn should_block_quit(app: &AppHandle) -> bool {
    let bridge = app.state::<Bridge>();
    bridge.dirty.load(Ordering::SeqCst) && !bridge.force_quit.load(Ordering::SeqCst)
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    let app = tauri::Builder::default()
        .plugin(tauri_plugin_opener::init())
        .plugin(tauri_plugin_dialog::init())
        .manage(Bridge::default())
        .invoke_handler(tauri::generate_handler![
            rpc,
            emulator_status,
            find_emulator_saves,
            allow_asset_dir,
            force_quit,
            #[cfg(debug_assertions)]
            debug_log
        ])
        .setup(|_app| {
            #[cfg(debug_assertions)]
            watch_eval_file(_app.handle().clone());
            Ok(())
        })
        .on_window_event(|window, event| {
            if let WindowEvent::CloseRequested { api, .. } = event {
                if should_block_quit(window.app_handle()) {
                    api.prevent_close();
                    let _ = window.emit("quit-requested", ());
                }
            }
        })
        .build(tauri::generate_context!())
        .expect("failed to start");

    app.run(|app, event| match event {
        RunEvent::ExitRequested { api, code, .. } => {
            // code is None when the user pressed ⌘Q / closed the last window
            if code.is_none() && should_block_quit(app) {
                api.prevent_exit();
                let _ = app.emit("quit-requested", ());
            }
        }
        RunEvent::Exit => {
            if let Some(mut sc) = app.state::<Bridge>().sidecar.lock().unwrap().take() {
                let _ = sc.child.kill();
            }
        }
        _ => {}
    });
}
