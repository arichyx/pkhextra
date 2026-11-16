//! 很薄的一层：拉起 C# 后台进程（pkhex-sidecar），把前端的请求按行转成 JSON 发过去。
//! 存档的所有逻辑都在 C# 那边（PKHeX.Core）。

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
    /// 主动换掉的（开发时换新版后台）：退出时不通知前端
    retired: Arc<AtomicBool>,
    /// 开发时：启动时 PKHEX_SIDECAR 实际指向的文件
    dev_target: Option<PathBuf>,
}

#[derive(Default)]
struct Bridge {
    sidecar: Mutex<Option<Sidecar>>,
    next_id: AtomicU64,
    /// 存档有没有没保存的修改（每次响应都会带上）。退出时用来拦一下。
    dirty: Arc<AtomicBool>,
    /// 用户已经确认“不保存直接退出”。
    force_quit: AtomicBool,
}

/// 开发时 PKHEX_SIDECAR 现在指向的文件（dev.sh 编译新版后台后会把 current 链接换到新目录）。
fn dev_target() -> Option<PathBuf> {
    std::env::var("PKHEX_SIDECAR").ok().map(|p| std::fs::canonicalize(&p).unwrap_or_else(|_| PathBuf::from(p)))
}

/// 找后台进程：开发时可以用 PKHEX_SIDECAR 指向 .dll 或可执行文件；
/// 打包后它就在主程序旁边（Contents/MacOS/pkhex-sidecar）。
fn sidecar_command() -> Result<Command, String> {
    if let Some(path) = dev_target() {
        let path = path.to_string_lossy().into_owned(); // 用实际路径，换新版时旧进程不受影响
        if path.ends_with(".dll") {
            let mut cmd = Command::new("dotnet");
            cmd.arg(path);
            return Ok(cmd);
        }
        return Ok(Command::new(path));
    }
    let exe = std::env::current_exe().map_err(|e| e.to_string())?;
    let dir = exe.parent().ok_or("找不到程序目录")?;
    let path: PathBuf = dir.join("pkhex-sidecar");
    if !path.exists() {
        return Err(format!("找不到后台进程：{}", path.display()));
    }
    Ok(Command::new(path))
}

fn spawn(app: &AppHandle, dirty: Arc<AtomicBool>) -> Result<Sidecar, String> {
    let mut child = sidecar_command()?
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::inherit())
        .spawn()
        .map_err(|e| format!("后台进程启动失败：{e}"))?;
    let stdin = child.stdin.take().ok_or("没有 stdin")?;
    let stdout = child.stdout.take().ok_or("没有 stdout")?;
    let pending: Pending = Arc::default();
    let alive = Arc::new(AtomicBool::new(true));
    let retired = Arc::new(AtomicBool::new(false));

    let (p, a, r, app) = (pending.clone(), alive.clone(), retired.clone(), app.clone());
    std::thread::spawn(move || {
        for line in BufReader::new(stdout).lines() {
            let Ok(line) = line else { break };
            let Ok(msg) = serde_json::from_str::<Value>(&line) else {
                eprintln!("[sidecar] 看不懂的输出：{line}");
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
        // 进程没了：所有等待中的请求都报错
        a.store(false, Ordering::SeqCst);
        for (_, tx) in p.lock().unwrap().drain() {
            let _ = tx.send(json!({ "error": { "message": "后台进程意外退出了" } }));
        }
        if !r.load(Ordering::SeqCst) {
            dirty.store(false, Ordering::SeqCst);
            let _ = app.emit("sidecar-exit", ());
        }
    });

    Ok(Sidecar { child, stdin, pending, alive, retired, dev_target: dev_target() })
}

/// 前端唯一的入口：rpc("open", {path})。返回原样的响应 {result | error, dirty}。
#[tauri::command]
async fn rpc(app: AppHandle, bridge: tauri::State<'_, Bridge>, method: String, params: Option<Value>) -> Result<Value, String> {
    let id = bridge.next_id.fetch_add(1, Ordering::SeqCst) + 1;
    let (tx, rx) = oneshot::channel();
    {
        let mut guard = bridge.sidecar.lock().unwrap();
        // 开发时编译了新版后台：在打开存档时换上（这时没有没保存的修改）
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
            return Err(format!("发不出请求：{e}"));
        }
    }
    rx.await.map_err(|_| "后台进程没有回应".to_string())
}

/// 让前端能显示这个文件夹里的图片（用户自己选的 PKHeX 精灵图目录）。
#[tauri::command]
fn allow_asset_dir(app: AppHandle, path: String) -> Result<(), String> {
    app.asset_protocol_scope().allow_directory(&path, true).map_err(|e| e.to_string())
}

/// 用户确认不保存，直接退出。
#[tauri::command]
fn force_quit(app: AppHandle, bridge: tauri::State<'_, Bridge>) {
    bridge.force_quit.store(true, Ordering::SeqCst);
    app.exit(0);
}

/// 调试用：前端把信息打到终端。
#[cfg(debug_assertions)]
#[tauri::command]
fn debug_log(msg: String) {
    eprintln!("[ui] {msg}");
}

/// 调试用：PKHEX_EVAL_FILE 指向的 JS 文件一变，就在页面里执行一次（只在 debug 构建里有）。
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
        .expect("启动失败");

    app.run(|app, event| match event {
        RunEvent::ExitRequested { api, code, .. } => {
            // code 为 None 表示用户按了 ⌘Q / 关掉最后一个窗口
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
