# utils/transfer_server.py
import json
import logging
import os
import sys
import urllib.parse
from datetime import datetime
from flask import Flask, redirect, request, jsonify, render_template_string
import threading

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
sys.stderr.reconfigure(encoding='utf-8', errors='replace')

def debug_print(*args, **kwargs):
    """Print to stdout and flush immediately so C# captures it."""
    print(*args, **kwargs)
    sys.stdout.flush()

app = Flask(__name__)
ROOT_FOLDER = ""
CURRENT_YEAR = 0
ACTIVE_CLIENTS = {}  # username -> {"ip": str, "last_seen": str}

ALLOWED_EXTENSIONS = {
    '.pdf', '.doc', '.docx', '.xls', '.xlsx', '.ppt', '.pptx',
    '.zip', '.rar', '.7z', '.tar', '.gz',
    '.jpg', '.jpeg', '.png', '.gif', '.bmp', '.tiff', '.webp',
    '.txt', '.csv', '.msg', '.eml',
    '.dwg', '.dxf',
}  # Whitelist — chỉ cho phép tài liệu văn phòng, cấm file thực thi (.exe/.bat/.vbs/.ps1/.py...)

def _is_allowed(filename: str) -> bool:
    _, ext = os.path.splitext(filename)
    return ext.lower() in ALLOWED_EXTENSIONS

# --- File logging (để debug ngay cả khi không có terminal) ---
appdata = os.environ.get("LOCALAPPDATA") or os.environ.get("APPDATA") or os.path.expanduser("~")
log_dir = os.path.join(appdata, "TaskApp")
try:
    os.makedirs(log_dir, exist_ok=True)
except Exception:
    pass
_log_path = os.path.join(log_dir, "flask_server.log")

_log = logging.getLogger('transfer_server')
_log.setLevel(logging.DEBUG)
_file_handler = logging.FileHandler(os.path.abspath(_log_path), encoding='utf-8')
_file_handler.setFormatter(logging.Formatter('%(asctime)s [%(levelname)s] %(message)s'))
_log.addHandler(_file_handler)
_log.propagate = False

# Giao diện HTML kéo thả Premium hỗ trợ kéo thả Folder đệ quy
HTML_TEMPLATE = """
<!DOCTYPE html>
<html lang="vi">
<head>
    <meta charset="UTF-8">
    <title>Cổng Nhận Tài Liệu - Tổ Thẩm Định</title>
    <link href="https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700&display=swap" rel="stylesheet">
    <style>
        body {
            font-family: 'Inter', sans-serif;
            background-color: #F4F6F9;
            color: #333;
            margin: 0;
            padding: 20px;
            display: flex;
            justify-content: center;
            align-items: center;
            min-height: 90vh;
        }
        .container {
            width: 100%;
            max-width: 600px;
            background: white;
            border-radius: 12px;
            box-shadow: 0 8px 30px rgba(0,0,0,0.08);
            padding: 30px;
            box-sizing: border-box;
        }
        h2 {
            color: #003366;
            margin-top: 0;
            font-weight: 700;
            font-size: 22px;
            text-align: center;
            letter-spacing: -0.5px;
        }
        .folder-info {
            background: #E1F5FE;
            color: #0288D1;
            padding: 10px 15px;
            border-radius: 6px;
            font-weight: 600;
            font-size: 13px;
            margin-bottom: 20px;
            text-align: center;
            word-break: break-all;
        }
        .upload-area {
            border: 2px dashed #B0BEC5;
            border-radius: 8px;
            padding: 40px 20px;
            text-align: center;
            cursor: pointer;
            transition: all 0.3s ease;
            background: #FAFAFA;
        }
        .upload-area:hover, .upload-area.dragover {
            border-color: #0078D4;
            background: #F0F4FF;
        }
        .upload-icon {
            font-size: 48px;
            color: #0078D4;
            margin-bottom: 10px;
        }
        .upload-text {
            font-size: 14px;
            color: #555;
        }
        #file-input { display: none; }
        .progress-container {
            margin-top: 20px;
            display: none;
        }
        .progress-bar {
            height: 8px;
            background-color: #E0E0E0;
            border-radius: 4px;
            overflow: hidden;
        }
        .progress-fill {
            height: 100%;
            width: 0%;
            background-color: #4CAF50;
            transition: width 0.1s linear;
        }
        .progress-text {
            font-size: 12px;
            color: #666;
            margin-top: 5px;
            text-align: right;
        }
        .file-list-section {
            margin-top: 30px;
        }
        .file-list-title {
            font-weight: 600;
            font-size: 15px;
            color: #003366;
            border-bottom: 2px solid #EEE;
            padding-bottom: 8px;
            margin-bottom: 12px;
        }
        .file-list-container {
            max-height: 250px;
            overflow-y: auto;
        }
        .file-item {
            display: flex;
            justify-content: space-between;
            align-items: center;
            padding: 8px 10px;
            border-bottom: 1px solid #F0F0F0;
            font-size: 13px;
        }
        .file-name {
            color: #333;
            font-weight: 500;
            overflow: hidden;
            text-overflow: ellipsis;
            white-space: nowrap;
            max-width: 75%;
            text-align: left;
        }
        .file-meta {
            color: #888;
            font-size: 11px;
            white-space: nowrap;
        }
        .status-msg {
            margin-top: 15px;
            padding: 10px;
            border-radius: 6px;
            font-size: 13px;
            display: none;
            text-align: center;
            font-weight: 600;
        }
        .status-success { background: #E8F5E9; color: #2E7D32; border: 1px solid #C8E6C9; }
        .status-error { background: #FFEBEE; color: #C62828; border: 1px solid #FFCDD2; }
    </style>
</head>
<body>
    <div class="container">
        <h2>Cổng Tải Tài Liệu Lên</h2>
        <div class="folder-info">
            Thư mục nhận: <span id="folder-name-lbl">Đang tải...</span>
        </div>
        
        <div class="upload-area" id="drop-zone" onclick="document.getElementById('file-input').click()">
            <div class="upload-icon">📤</div>
            <div class="upload-text">Kéo thả file/folder vào đây hoặc <b>Nhấp để chọn file</b></div>
            <input type="file" id="file-input" multiple>
        </div>

        <div class="progress-container" id="progress-area">
            <div class="progress-bar">
                <div class="progress-fill" id="progress-fill"></div>
            </div>
            <div class="progress-text" id="progress-lbl">Đang tải lên: 0%</div>
        </div>

        <div class="status-msg" id="status-box"></div>

        <div class="file-list-section">
            <div class="file-list-title">Tài liệu đã nhận gần đây</div>
            <div class="file-list-container" id="file-list">
                <div style="text-align: center; color: #888; padding: 15px; font-size: 13px;">Chưa có tài liệu nào</div>
            </div>
        </div>
    </div>

    <script>
        const urlParams = new URLSearchParams(window.location.search);
        const rawFolder = urlParams.get('folder') || 'Thư mục chung';
        const folderName = decodeURIComponent(rawFolder);
        
        document.getElementById('folder-name-lbl').textContent = folderName;

        const dropZone = document.getElementById('drop-zone');
        const fileInput = document.getElementById('file-input');
        const progressArea = document.getElementById('progress-area');
        const progressFill = document.getElementById('progress-fill');
        const progressLbl = document.getElementById('progress-lbl');
        const statusBox = document.getElementById('status-box');
        const fileListContainer = document.getElementById('file-list');

        // Ngăn chặn hành vi mặc định khi kéo thả file vào trình duyệt
        ['dragenter', 'dragover', 'dragleave', 'drop'].forEach(eventName => {
            dropZone.addEventListener(eventName, e => e.preventDefault(), false);
            document.body.addEventListener(eventName, e => e.preventDefault(), false);
        });

        // Hiệu ứng kéo thả
        ['dragenter', 'dragover'].forEach(eventName => {
            dropZone.addEventListener(eventName, () => dropZone.classList.add('dragover'), false);
        });
        ['dragleave', 'drop'].forEach(eventName => {
            dropZone.addEventListener(eventName, () => dropZone.classList.remove('dragover'), false);
        });

        // Hàm đệ quy quét tất cả các file từ entries (Kéo thả cả folder)
        async function scanFiles(entry, fileList = []) {
            if (entry.isFile) {
                const file = await new Promise((resolve) => entry.file(resolve));
                // Lấy đường dẫn tương đối (bỏ dấu gạch chéo đầu tiên)
                const relativePath = entry.fullPath.startsWith('/') ? entry.fullPath.substring(1) : entry.fullPath;
                file.relativePath = relativePath;
                fileList.push(file);
            } else if (entry.isDirectory) {
                const reader = entry.createReader();
                let entries = [];
                const readAllEntries = async () => {
                    const results = await new Promise((resolve) => reader.readEntries(resolve));
                    if (results.length > 0) {
                        entries = entries.concat(results);
                        await readAllEntries();
                    }
                };
                await readAllEntries();
                for (const subEntry of entries) {
                    await scanFiles(subEntry, fileList);
                }
            }
            return fileList;
        }

        // Khi drop file/folder
        dropZone.addEventListener('drop', async e => {
            const items = e.dataTransfer.items;
            if (!items) return;
            
            const entries = [];
            for (let i = 0; i < items.length; i++) {
                const item = items[i];
                if (item.kind === 'file') {
                    const entry = item.webkitGetAsEntry();
                    if (entry) {
                        entries.push(entry);
                    }
                }
            }
            
            if (entries.length > 0) {
                progressArea.style.display = 'block';
                progressFill.style.width = '0%';
                progressLbl.textContent = 'Đang quét thư mục...';
                
                let allFiles = [];
                for (const entry of entries) {
                    await scanFiles(entry, allFiles);
                }
                
                if (allFiles.length > 0) {
                    uploadFiles(allFiles);
                } else {
                    progressArea.style.display = 'none';
                }
            }
        });

        // Khi chọn file qua nút bấm (chọn file đơn lẻ)
        fileInput.addEventListener('change', () => {
            if (fileInput.files.length > 0) {
                uploadFiles(Array.from(fileInput.files));
            }
        });

        // Tải danh sách file đã có
        function loadFiles() {
            fetch(`/colleague/files?folder=${encodeURIComponent(folderName)}`)
                .then(res => res.json())
                .then(data => {
                    if (!Array.isArray(data)) {
                        console.error("Lỗi lấy danh sách file:", data.message || "Server error");
                        return;
                    }
                    if (data.length === 0) {
                        fileListContainer.innerHTML = '<div style="text-align: center; color: #888; padding: 15px; font-size: 13px;">Chưa có tài liệu nào</div>';
                        return;
                    }
                    fileListContainer.innerHTML = data.map(f => `
                        <div class="file-item">
                            <span class="file-name" title="${f.name}">${f.name}</span>
                            <span class="file-meta">${f.size} MB</span>
                        </div>
                    `).join('');
                })
                .catch(err => console.error("Lỗi lấy danh sách file:", err));
        }

        // Hàm upload file sử dụng XMLHttpRequest để hiển thị Progress bar
        function uploadFiles(files) {
            const formData = new FormData();
            formData.append('folder', folderName);
            for (let i = 0; i < files.length; i++) {
                const file = files[i];
                // Gửi kèm relativePath nếu có (kéo thả folder) hoặc file.name
                const filepath = file.relativePath || file.name;
                formData.append('files', file, filepath);
            }

            const xhr = new XMLHttpRequest();
            xhr.open('POST', '/colleague/upload', true);

            // Hiển thị progress bar
            progressArea.style.display = 'block';
            statusBox.style.display = 'none';

            xhr.upload.onprogress = e => {
                if (e.lengthComputable) {
                    const percent = Math.round((e.loaded / e.total) * 100);
                    progressFill.style.width = percent + '%';
                    progressLbl.textContent = `Đang tải lên: ${percent}%`;
                }
            };

            xhr.onload = () => {
                progressArea.style.display = 'none';
                statusBox.style.display = 'block';
                
                if (xhr.status === 200) {
                    const res = JSON.parse(xhr.responseText);
                    statusBox.className = 'status-msg status-success';
                    statusBox.textContent = `Thành công: Đã tải lên ${res.files.length} file!`;
                    loadFiles();
                } else {
                    statusBox.className = 'status-msg status-error';
                    statusBox.textContent = 'Thất bại: Đã có lỗi xảy ra khi tải file!';
                }
            };

            xhr.onerror = () => {
                progressArea.style.display = 'none';
                statusBox.style.display = 'block';
                statusBox.className = 'status-msg status-error';
                statusBox.textContent = 'Lỗi kết nối mạng!';
            };

            xhr.send(formData);
        }

        // Chạy lần đầu
        loadFiles();
    </script>
</body>
</html>
"""

# ──────────────────────────────────────────────
# LAN Anchor Protocol (LAP) — API routes
# ──────────────────────────────────────────────

def track_client():
    username = request.headers.get("X-User-Name", "").strip()
    ip = request.headers.get("X-User-IP", request.remote_addr or "")
    debug_print(f"[transfer_server] REQUEST {request.method} {request.path} from user={username!r} ip={ip}")
    if username:
        ACTIVE_CLIENTS[username] = {
            "ip": ip,
            "last_seen": datetime.now().isoformat()
        }

def get_one_drive_root():
    taskapp_dir = os.path.join(ROOT_FOLDER, f"Năm {CURRENT_YEAR}", "TaskApp")
    return taskapp_dir

def safe_int(val, default=0):
    try:
        if val is None:
            return default
        return int(val)
    except (ValueError, TypeError):
        return default

def load_tasks_json():
    path = os.path.join(get_one_drive_root(), "tasks.json")
    if not os.path.exists(path):
        return []
    with open(path, "r", encoding="utf-8") as f:
        try:
            tasks = json.load(f)
            if isinstance(tasks, list):
                for t in tasks:
                    if isinstance(t, dict):
                        if "id" in t:
                            t["id"] = safe_int(t["id"])
                        if "year" in t:
                            t["year"] = safe_int(t["year"])
            return tasks
        except Exception as ex:
            _log.error(f"Error loading tasks.json: {ex}")
            return []

def save_tasks_json(tasks):
    path = os.path.join(get_one_drive_root(), "tasks.json")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(tasks, f, ensure_ascii=False, indent=2)

def load_legacy_tasks():
    path = os.path.join(get_one_drive_root(), "tasks_legacy.json")
    if not os.path.exists(path):
        return []
    with open(path, "r", encoding="utf-8") as f:
        try:
            tasks = json.load(f)
            if isinstance(tasks, list):
                for t in tasks:
                    if isinstance(t, dict):
                        if "id" in t:
                            t["id"] = safe_int(t["id"])
                        if "year" in t:
                            t["year"] = safe_int(t["year"])
            return tasks
        except Exception as ex:
            _log.error(f"Error loading legacy tasks: {ex}")
            return []

@app.route('/api/ping')
def api_ping():
    username = request.headers.get("X-User-Name", "").strip()
    ip = request.headers.get("X-User-IP", request.remote_addr or "")
    if username:
        ACTIVE_CLIENTS[username] = {
            "ip": ip,
            "last_seen": datetime.now().isoformat()
        }
    return jsonify({
        "status": "ok",
        "host_user": os.environ.get("TRANSFER_USER", ""),
        "active_clients": ACTIVE_CLIENTS
    })

@app.route('/api/tasks', methods=['GET'])
def api_get_tasks():
    track_client()
    tasks = load_tasks_json()
    legacy = load_legacy_tasks()
    # Merge legacy vào, tránh trùng id+year
    seen = {(t.get("id"), t.get("year")) for t in tasks}
    for t in legacy:
        key = (t.get("id"), t.get("year"))
        if key not in seen:
            tasks.append(t)
            seen.add(key)
    # Sort: year DESC, id DESC
    tasks.sort(key=lambda t: (-t.get("year", 0), -t.get("id", 0)))
    return jsonify(tasks)

@app.route('/api/tasks', methods=['POST'])
def api_create_task():
    track_client()
    data = request.get_json()
    if not data:
        return jsonify({"status": "error", "message": "No JSON body"}), 400
    tasks = load_tasks_json()
    tasks.append(data)
    save_tasks_json(tasks)
    return jsonify({"status": "success", "task": data})

@app.route('/api/tasks/<int:task_id>/<int:year>', methods=['PUT'])
def api_update_task(task_id, year):
    track_client()
    data = request.get_json()
    if not data:
        return jsonify({"status": "error", "message": "No JSON body"}), 400
    tasks = load_tasks_json()
    for i, t in enumerate(tasks):
        if t.get("id") == task_id and t.get("year") == year:
            tasks[i] = data
            save_tasks_json(tasks)
            return jsonify({"status": "success", "task": data})
    return jsonify({"status": "error", "message": "Task not found"}), 404

@app.route('/api/tasks/<int:task_id>/<int:year>', methods=['DELETE'])
def api_delete_task(task_id, year):
    track_client()
    tasks = load_tasks_json()
    new_tasks = [t for t in tasks if not (t.get("id") == task_id and t.get("year") == year)]
    if len(new_tasks) == len(tasks):
        return jsonify({"status": "error", "message": "Task not found"}), 404
    save_tasks_json(new_tasks)
    return jsonify({"status": "success"})

@app.route('/api/tasks/wait_change', methods=['GET'])
def api_wait_change():
    import time
    client_mtime = request.args.get("mtime", 0.0, type=float)
    path = os.path.join(get_one_drive_root(), "tasks.json")
    
    for _ in range(20):
        if os.path.exists(path):
            current_mtime = os.path.getmtime(path)
            if current_mtime > client_mtime:
                return jsonify({"changed": True, "mtime": current_mtime})
        elif client_mtime > 0.0:
            return jsonify({"changed": True, "mtime": 0.0})
        time.sleep(1)
        
    current_mtime = os.path.getmtime(path) if os.path.exists(path) else 0.0
    return jsonify({"changed": False, "mtime": current_mtime})

# ──────────────────────────────────────────────

@app.route('/api/activities', methods=['POST'])
def api_activities():
    """Nhận danh sách folder cần quét, trả về activity trong 30 ngày gần đây."""
    track_client()
    try:
        data = request.get_json()
        if not isinstance(data, list):
            return jsonify({"status": "error", "message": "Expected JSON array"}), 400

        if not ROOT_FOLDER or not os.path.isdir(ROOT_FOLDER):
            return jsonify({"status": "error", "message": "ROOT_FOLDER not configured"}), 500

        activities = []
        now = datetime.now()
        thirty_days_ago = now.timestamp() - (30 * 24 * 3600)

        ALLOWED_EXT = {
            '.pdf', '.doc', '.docx', '.xls', '.xlsx', '.ppt', '.pptx',
            '.zip', '.rar', '.7z', '.tar', '.gz',
            '.jpg', '.jpeg', '.png', '.gif', '.bmp', '.tiff', '.webp',
            '.txt', '.csv', '.msg', '.eml', '.dwg', '.dxf'
        }

        for entry in data:
            folder = entry.get("folder", "")
            year = entry.get("year", CURRENT_YEAR)
            author = entry.get("author", "")
            is_private = entry.get("is_private", False)
            target_user = entry.get("target_user", "")

            if not folder:
                continue

            # Build path on disk
            if is_private and target_user:
                # Private path: ROOT_FOLDER/{UserPrivatePath}/Năm {year}/{privateName}/{folder}
                # Simplified: use ROOT_FOLDER/Năm {year}/{folder}
                target_dir = os.path.join(ROOT_FOLDER, f"Năm {year}", folder)
            else:
                target_dir = os.path.join(ROOT_FOLDER, f"Năm {year}", folder)

            if not os.path.isdir(target_dir):
                debug_print(f"[api_activities] Folder not found: {target_dir}")
                continue

            try:
                for fname in os.listdir(target_dir):
                    fpath = os.path.join(target_dir, fname)
                    if not os.path.isfile(fpath):
                        continue

                    _, ext = os.path.splitext(fname)
                    if ext.lower() not in ALLOWED_EXT:
                        continue
                    if fname.startswith('~$') or fname.endswith('.json'):
                        continue

                    mtime = os.path.getmtime(fpath)
                    if mtime < thirty_days_ago:
                        continue

                    # Use request header user as modifier (host's best guess)
                    username = request.headers.get("X-User-Name", "").strip() or author
                    display_name = username  # Will be mapped on C# side
                    initials = username[:2].upper()

                    activities.append({
                        "id": fpath,
                        "userName": display_name,
                        "userAvatar": initials,
                        "actionDescription": f'đã cập nhật "{fname}"',
                        "timestamp": datetime.fromtimestamp(mtime).isoformat(),
                        "folderName": folder,
                        "relativePath": os.path.join(f"Năm {year}", folder).replace("\\", "/"),
                        "fileName": fname
                    })
            except OSError as e:
                _log.error(f"[api_activities] Error scanning {target_dir}: {e}")

        # Sort by timestamp descending
        activities.sort(key=lambda a: a["timestamp"], reverse=True)
        debug_print(f"[api_activities] Returned {len(activities)} activities")
        return jsonify(activities)

    except Exception as e:
        _log.error(f"[api_activities] Error: {e}", exc_info=True)
        return jsonify({"status": "error", "message": str(e)}), 500

# ──────────────────────────────────────────────

@app.route('/debug')
def debug_info():
    import platform
    info = {
        "status": "running",
        "root_folder": ROOT_FOLDER,
        "current_year": CURRENT_YEAR,
        "cwd": os.getcwd(),
        "python": sys.version,
        "platform": platform.platform(),
        "active_clients": ACTIVE_CLIENTS,
        "log_path": _log_path,
    }
    return jsonify(info)

@app.errorhandler(Exception)
def handle_global_error(e):
    """Bắt mọi exception chưa được xử lý ở cấp Flask/Werkzeug."""
    import traceback
    _log.error(f"[GLOBAL_ERROR] {type(e).__name__}: {e}\n{traceback.format_exc()}")
    return jsonify({"status": "error", "message": str(e)}), 500


@app.route('/')
def index_redirect():
    return redirect('/transfer')

@app.route('/transfer')
def transfer_page():
    folder = request.args.get('folder', '')
    debug_print(f"[transfer_server] GET /transfer folder={folder!r}")
    _log.info(f"GET /transfer folder={folder!r}")
    return render_template_string(HTML_TEMPLATE)

@app.route('/colleague/upload', methods=['POST'])
def upload_files():
    from werkzeug.exceptions import ClientDisconnected
    try:
        if not ROOT_FOLDER:
            return jsonify({"status": "error", "message": "Server chưa được khởi tạo (ROOT_FOLDER trống)"}), 500

        folder_param = request.form.get('folder', 'Thư mục chung')
        clean_folder_name = folder_param
        target_dir = os.path.join(ROOT_FOLDER, f"Năm {CURRENT_YEAR}", clean_folder_name)

        _log.info(f"[upload] target_dir={target_dir!r} (len={len(target_dir)})")
        os.makedirs(target_dir, exist_ok=True)

        uploaded_files = request.files.getlist('files')
        saved_info = []

        for file in uploaded_files:
            if file.filename == '':
                continue

            if not _is_allowed(file.filename):
                _log.warning(f"[upload] Từ chối file không được phép: {file.filename}")
                continue

            filename_normalized = file.filename.replace('\\', '/')
            filename_clean = '/'.join([p for p in filename_normalized.split('/') if p not in ['.', '..', '']])
            if not filename_clean:
                continue

            final_path = os.path.join(target_dir, filename_clean)
            _log.info(f"[upload] saving to={final_path!r} (len={len(final_path)})")

            parent_dir = os.path.dirname(final_path)
            if parent_dir:
                os.makedirs(parent_dir, exist_ok=True)
            file.save(final_path)
            saved_info.append(filename_clean)

        return jsonify({
            "status": "success",
            "message": f"Đã nhận file vào: {clean_folder_name}",
            "files": saved_info
        })
    except ClientDisconnected:
        # Browser/AV đóng kết nối giữa chừng — không cần response vì client đã rời
        _log.warning("[upload] ClientDisconnected — browser đóng kết nối trong lúc upload (AV/Firewall?)")
        return "", 499
    except OSError as e:
        _log.error(f"[upload] OSError WinError={getattr(e, 'winerror', 'N/A')}: {e}", exc_info=True)
        return jsonify({"status": "error", "message": f"Lỗi hệ thống: {e}"}), 500
    except Exception as e:
        _log.error(f"[upload] Error: {e}", exc_info=True)
        return jsonify({"status": "error", "message": str(e)}), 500

@app.route('/colleague/files', methods=['GET'])
def get_uploaded_files():
    try:
        folder_param = request.args.get('folder', 'Thư mục chung')
        clean_folder_name = urllib.parse.unquote(folder_param)
        target_dir = os.path.join(ROOT_FOLDER, f"Năm {CURRENT_YEAR}", clean_folder_name)

        if not os.path.exists(target_dir):
            return jsonify([])

        files_list = []
        for root, dirs, files in os.walk(target_dir):
            for file in files:
                path = os.path.join(root, file)
                rel_name = os.path.relpath(path, target_dir).replace('\\', '/')
                stats = os.stat(path)
                files_list.append({
                    "name": rel_name,
                    "size": round(stats.st_size / (1024 * 1024), 2),
                    "time": stats.st_mtime
                })

        files_list.sort(key=lambda x: x['time'], reverse=True)
        return jsonify(files_list)
    except Exception as e:
        print(f"[get_uploaded_files] Error: {e}")
        return jsonify([])  # Luôn trả về array để JS không bị lỗi .map()

def start_parent_monitor():
    def monitor():
        import ctypes
        import time
        try:
            ppid = os.getppid()
            if ppid > 1:
                # SYNCHRONIZE access right (0x00100000)
                SYNCHRONIZE = 0x00100000
                kernel32 = ctypes.windll.kernel32
                handle = kernel32.OpenProcess(SYNCHRONIZE, False, ppid)
                if handle:
                    _log.info(f"[monitor] Monitoring parent process PID={ppid}")
                    # Wait for parent process to exit
                    kernel32.WaitForSingleObject(handle, 0xFFFFFFFF)
                    kernel32.CloseHandle(handle)
                    _log.info("[monitor] Parent process exited. Stopping server...")
                    os._exit(0)
        except Exception as e:
            _log.error(f"[monitor] Error: {e}", exc_info=True)

    t = threading.Thread(target=monitor, daemon=True)
    t.start()

def start_flask_server(root_folder, current_year, port=9876):
    global ROOT_FOLDER, CURRENT_YEAR
    ROOT_FOLDER = root_folder
    CURRENT_YEAR = current_year

    debug_print(f"[transfer_server] START_FLASK_SERVER root={root_folder!r} year={current_year} port={port}")
    _log.info(f"start_flask_server called: root={root_folder!r} year={current_year} port={port}")

    if not root_folder or not os.path.isdir(root_folder):
        debug_print(f"[transfer_server] WARNING: root folder does not exist: {root_folder!r}")
        _log.warning(f"Root folder does not exist: {root_folder!r}")
    else:
        debug_print(f"[transfer_server] Root folder OK: {root_folder}")
        _log.info(f"Root folder OK: {root_folder}")
        taskapp_dir = os.path.join(root_folder, f"Năm {current_year}", "TaskApp")
        if os.path.isdir(taskapp_dir):
            files = os.listdir(taskapp_dir)
            debug_print(f"[transfer_server] TaskApp dir contents ({taskapp_dir}): {files}")
            _log.info(f"TaskApp dir contents: {files}")
        else:
            debug_print(f"[transfer_server] TaskApp dir NOT found: {taskapp_dir}")
            _log.warning(f"TaskApp dir NOT found: {taskapp_dir}")

    def run():
        debug_print(f"[transfer_server] Flask app.run starting on 0.0.0.0:{port}...")
        _log.info(f"Flask app.run starting on 0.0.0.0:{port}")
        app.run(host='0.0.0.0', port=port, debug=False, use_reloader=False)

    server_thread = threading.Thread(target=run, daemon=True)
    server_thread.start()
    debug_print(f"[transfer_server] Flask thread started, waiting for port {port}...")
    _log.info(f"Flask thread started")
    return server_thread


if __name__ == "__main__":
    root = os.environ.get("TRANSFER_ROOT", "")
    port_str = os.environ.get("TRANSFER_PORT", "9876")
    port = int(port_str) if port_str.isdigit() else 9876
    year_str = os.environ.get("TRANSFER_YEAR", "")
    year = int(year_str) if year_str.isdigit() else 0
    if year == 0:
        from datetime import date
        year = date.today().year
    
    debug_print(f"[transfer_server] === STARTUP === port={port} year={year} root={root!r}")
    debug_print(f"[transfer_server] CWD={os.getcwd()}")
    debug_print(f"[transfer_server] Python={sys.version}")
    _log.info(f"=== STARTUP === port={port} year={year} root={root!r}")
    
    # NOTE: C# side uses SetJobKillOnClose (Job Object) for process lifecycle.
    # start_parent_monitor() is REMOVED because os.getppid() returns PyInstaller
    # bootstrap PID (not C# parent), causing false exit on boot.
    start_flask_server(root, year, port)
    debug_print(f"[transfer_server] Server thread launched. Entering wait loop.")
    threading.Event().wait()  # Keep alive
