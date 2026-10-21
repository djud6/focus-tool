#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

use serde::Serialize;

#[derive(Serialize)]
struct ServiceResponse {
    status: u16,
    body: String,
}

// Only this fixed loopback service can receive credentials. The webview never
// receives the token or gets an arbitrary HTTP/file-access command.
#[tauri::command]
async fn service_request(path: String, method: String, body: Option<String>) -> Result<ServiceResponse, String> {
    let is_breaks = path == "/breaks" || path.starts_with("/breaks/");
    if !(path.starts_with("/api/") || path.starts_with("/ext/") || is_breaks)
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
    if path.starts_with("/api/") || is_breaks {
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

fn main() {
    tauri::Builder::default()
        .invoke_handler(tauri::generate_handler![service_request])
        .run(tauri::generate_context!())
        .expect("Could not run Follow-Through");
}
