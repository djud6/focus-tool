#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

use serde::Serialize;
use tauri::{Manager, PhysicalPosition, WebviewUrl, WebviewWindowBuilder, WindowEvent};
use tauri_plugin_autostart::{MacosLauncher, ManagerExt};
use tauri_plugin_global_shortcut::{Code, GlobalShortcutExt, Modifiers, Shortcut, ShortcutState};
use tauri_plugin_notification::NotificationExt;

/// Passed when Windows starts the app at login: open quietly, minimised, with the
/// mini timer in the corner, rather than putting a window in the person's face.
const BACKGROUND_ARG: &str = "--background";

#[derive(Serialize)]
struct ServiceResponse {
    status: u16,
    body: String,
}

// Only this fixed loopback service can receive credentials. The webview never
// receives the token or gets an arbitrary HTTP/file-access command.
#[tauri::command]
async fn service_request(path: String, method: String, body: Option<String>) -> Result<ServiceResponse, String> {
    if !(path.starts_with("/api/") || path.starts_with("/ext/"))
        || path.contains(['\\', '#', '\r', '\n'])
        || path.split('?').next().unwrap_or("").split('/').any(|part| part == ".." || part.contains('%'))
    {
        return Err("Unsupported service path.".into());
    }
    let method = match method.as_str() {
        "GET" => reqwest::Method::GET,
        "POST" => reqwest::Method::POST,
        "PATCH" => reqwest::Method::PATCH,
        "DELETE" => reqwest::Method::DELETE,
        "PUT" => reqwest::Method::PUT,
        _ => return Err("Unsupported service method.".into()),
    };
    let client = reqwest::Client::builder()
        .redirect(reqwest::redirect::Policy::none())
        .no_proxy()
        .timeout(std::time::Duration::from_secs(15))
        .build().map_err(|_| "Could not create service client.")?;
    let mut request = client.request(method, format!("http://127.0.0.1:47810{path}"))
        .header("Content-Type", "application/json");
    if path.starts_with("/api/") {
        let token = std::fs::read_to_string(r"C:\ProgramData\FocusTool\api-token")
            .map_err(|_| "Could not read the Focus Tool service token.")?;
        request = request.bearer_auth(token.trim());
    }
    if let Some(body) = body { request = request.body(body); }
    let response = request.send().await.map_err(|_| "The Focus Tool service is not running.")?;
    let status = response.status().as_u16();
    let body = response.text().await.map_err(|_| "Could not read the service response.")?;
    Ok(ServiceResponse { status, body })
}

#[tauri::command]
fn show_main(app: tauri::AppHandle) {
    if let Some(main) = app.get_webview_window("main") {
        let _ = main.unminimize();
        let _ = main.show();
        let _ = main.set_focus();
    }
}

#[tauri::command]
fn set_mini_visible(app: tauri::AppHandle, visible: bool) {
    if let Some(mini) = app.get_webview_window("mini") {
        let _ = if visible { mini.show() } else { mini.hide() };
    }
}

// Opens Windows' own Installed apps page, where Follow-Through is uninstalled. A
// fixed URI, so the webview cannot use this to start anything else.
#[tauri::command]
fn open_apps_settings() -> Result<(), String> {
    std::process::Command::new("explorer.exe")
        .arg("ms-settings:appsfeatures")
        .spawn()
        .map(|_| ())
        .map_err(|e| e.to_string())
}

// Starting with Windows. The webview asks through these two commands only; it gets
// no wider access to the autostart plugin.
#[tauri::command]
fn get_autostart(app: tauri::AppHandle) -> Result<bool, String> {
    app.autolaunch().is_enabled().map_err(|e| e.to_string())
}

#[tauri::command]
fn set_autostart(app: tauri::AppHandle, enabled: bool) -> Result<bool, String> {
    let launcher = app.autolaunch();
    if enabled { launcher.enable() } else { launcher.disable() }.map_err(|e| e.to_string())?;
    launcher.is_enabled().map_err(|e| e.to_string())
}

/// Ctrl+Shift+Space from anywhere: bring the main window forward with quick capture
/// open. The page listens for a fixed DOM event; nothing else is evaluated.
fn open_capture(app: &tauri::AppHandle) {
    if let Some(main) = app.get_webview_window("main") {
        let _ = main.unminimize();
        let _ = main.show();
        let _ = main.set_focus();
        let _ = main.eval("window.dispatchEvent(new Event('follow-through:capture'))");
    }
}

// The mini timer's end-of-session alert. Fixed-size text only; the webview cannot
// use this to raise anything else.
#[tauri::command]
fn notify(app: tauri::AppHandle, title: String, body: String) -> Result<(), String> {
    let clip = |s: String| s.chars().take(120).collect::<String>();
    app.notification().builder().title(clip(title)).body(clip(body)).show().map_err(|e| e.to_string())
}

/// The mini timer: frameless, always on top, out of the taskbar, in the
/// bottom-right corner of the screen's work area (clear of the taskbar).
fn open_mini(app: &tauri::App) -> tauri::Result<()> {
    let mini = WebviewWindowBuilder::new(app, "mini", WebviewUrl::App("index.html?view=mini".into()))
        .title("Follow-Through timer")
        .inner_size(232.0, 300.0)
        .resizable(false)
        .decorations(false)
        .transparent(true)
        .shadow(false)
        .always_on_top(true)
        .skip_taskbar(true)
        .visible(false)
        .build()?;

    if let Some(monitor) = mini.primary_monitor()? {
        let area = monitor.work_area();
        let size = mini.outer_size()?;
        let margin = (16.0 * monitor.scale_factor()) as i32;
        mini.set_position(PhysicalPosition::new(
            area.position.x + area.size.width as i32 - size.width as i32 - margin,
            area.position.y + area.size.height as i32 - size.height as i32 - margin,
        ))?;
    }

    mini.show()
}

fn main() {
    tauri::Builder::default()
        .plugin(tauri_plugin_notification::init())
        .plugin(tauri_plugin_autostart::init(MacosLauncher::LaunchAgent, Some(vec![BACKGROUND_ARG])))
        .plugin(
            tauri_plugin_global_shortcut::Builder::new()
                .with_handler(|app, shortcut, event| {
                    if event.state() == ShortcutState::Pressed
                        && shortcut.matches(Modifiers::CONTROL | Modifiers::SHIFT, Code::Space)
                    {
                        open_capture(app);
                    }
                })
                .build(),
        )
        .invoke_handler(tauri::generate_handler![
            service_request, show_main, set_mini_visible, notify, open_apps_settings, get_autostart, set_autostart
        ])
        .setup(|app| {
            open_mini(app)?;
            // Another program may already own the shortcut. Capture still works
            // inside the window, so that is worth a log line, not a failed start.
            let capture = Shortcut::new(Some(Modifiers::CONTROL | Modifiers::SHIFT), Code::Space);
            if let Err(e) = app.global_shortcut().register(capture) {
                eprintln!("Ctrl+Shift+Space is taken by another program: {e}");
            }
            if std::env::args().any(|a| a == BACKGROUND_ARG) {
                if let Some(main) = app.get_webview_window("main") {
                    let _ = main.minimize();
                }
            }
            Ok(())
        })
        // Closing the main window quits, mini timer included, so nothing is left
        // running invisibly. Blocking is the service's job and carries on regardless.
        .on_window_event(|window, event| {
            if window.label() == "main" {
                if let WindowEvent::CloseRequested { .. } = event {
                    window.app_handle().exit(0);
                }
            }
        })
        .run(tauri::generate_context!())
        .expect("Could not run Follow-Through");
}

#[cfg(test)]
mod tests {
    use super::service_request;

    #[test]
    fn rejects_untrusted_paths_before_reading_credentials_or_sending_requests() {
        for path in [
            "https://example.com/api/status", "//example.com/api/status",
            "/api/../ext/plan", "/api/%2e%2e/ext/plan", "/api/status#fragment",
            "/api/status\r\nInjected: true", "/api/\\example.com", "/breaks",
        ] {
            let result = tauri::async_runtime::block_on(service_request(path.into(), "GET".into(), None));
            assert_eq!(result.err().as_deref(), Some("Unsupported service path."), "{path:?}");
        }
    }

    #[test]
    fn rejects_unsupported_methods_before_reading_credentials_or_sending_requests() {
        let result = tauri::async_runtime::block_on(service_request("/api/status".into(), "CONNECT".into(), None));
        assert_eq!(result.err().as_deref(), Some("Unsupported service method."));
    }
}
