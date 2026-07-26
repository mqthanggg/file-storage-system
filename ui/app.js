const API_BASE = "http://localhost:5057";
let currentPath = "/";

document.addEventListener("DOMContentLoaded", () => {
    const token = localStorage.getItem("jwt");
    if (token) {
        showMainSection();
    }
});

function showError(msg) {
    const errorDiv = document.getElementById("error-display");
    errorDiv.innerText = msg;
    errorDiv.style.display = "block";
    setTimeout(() => {
        errorDiv.style.display = "none";
    }, 6000);
}

function clearError() {
    const errorDiv = document.getElementById("error-display");
    errorDiv.innerText = "";
    errorDiv.style.display = "none";
}

function authHeaders() {
    const token = localStorage.getItem("jwt");
    return {
        Authorization: `Bearer ${token}`,
    };
}

async function login() {
    clearError();
    const username = document.getElementById("username").value.trim();
    const password = document.getElementById("password").value.trim();

    if (!username || !password) {
        showError("Please enter both username and password.");
        return;
    }

    try {
        const res = await fetch(`${API_BASE}/v1/api/auth/login`, {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ username, password }),
        });

        const data = await res.json();
        if (!res.ok) {
            throw new Error(data.message || data.error || "Login failed");
        }

        localStorage.setItem("jwt", data.token);
        localStorage.setItem("username", username);
        showMainSection();
    } catch (err) {
        showError(err.message);
    }
}

function logout() {
    localStorage.removeItem("jwt");
    localStorage.removeItem("username");
    document.getElementById("login-section").style.display = "block";
    document.getElementById("main-section").style.display = "none";
}

function showMainSection() {
    document.getElementById("login-section").style.display = "none";
    document.getElementById("main-section").style.display = "block";
    document.getElementById("logged-username").innerText =
        localStorage.getItem("username") || "User";
    loadDirectory("/");
}

async function initStorage() {
    clearError();
    try {
        const res = await fetch(`${API_BASE}/v1/api/init`, {
            method: "POST",
            headers: { ...authHeaders() },
        });

        if (!res.ok) {
            const data = await res.json();
            throw new Error(
                data.message || data.error || "Initialization failed.",
            );
        }

        alert("Storage initialized successfully!");
        loadDirectory("/");
    } catch (err) {
        showError(err.message);
    }
}

async function loadDirectory(path) {
    clearError();
    currentPath = path;
    updateBreadcrumb(path);

    try {
        const res = await fetch(
            `${API_BASE}/v1/api/directory?path=${encodeURIComponent(path)}`,
            {
                headers: authHeaders(),
            },
        );

        const data = await res.json();
        if (!res.ok) {
            throw new Error(
                data.message || data.error || "Failed to load directory.",
            );
        }

        renderFileList(data.children || []);
    } catch (err) {
        showError(err.message);
    }
}

function updateBreadcrumb(path) {
    const parts = path.split("/").filter(Boolean);
    let html = '<a href="#" onclick="loadDirectory(\'/\')">root</a>';
    let accumulated = "";
    parts.forEach((part) => {
        accumulated += "/" + part;
        const currentAccum = accumulated;
        html += ` / <a href="#" onclick="loadDirectory('${currentAccum}')">${part}</a>`;
    });
    document.getElementById("breadcrumb").innerHTML = html;
}

function renderFileList(children) {
    const tbody = document.getElementById("file-list-body");
    tbody.innerHTML = "";

    if (children.length === 0) {
        tbody.innerHTML =
            '<tr><td colspan="6" class="text-muted">Folder is empty.</td></tr>';
        return;
    }

    children.forEach((item) => {
        const icon = getFileIcon(item.name, item.type);
        const size = item.type === "file" ? formatSize(item.sizeBytes) : "—";
        const date = item.updatedAt
            ? new Date(item.updatedAt).toLocaleString()
            : "—";

        const nameLink =
            item.type === "directory"
                ? `<a href="#" onclick="loadDirectory('${item.path}')">${item.name}</a>`
                : item.name;

        const fullPath =
            item.type === "file"
                ? (currentPath === "/" ? "/" + item.name : `${currentPath}/${item.name}`)
                : item.path;

        const actions =
            item.type === "directory"
                ? `<button class="btn btn-sm btn-secondary" onclick="renameItem('directory','${item.path}','${item.name}',${item.version})">Rename</button>
         <button class="btn btn-sm btn-danger" onclick="deleteDirectory('${item.path}')">Delete</button>`
                : `<button class="btn btn-sm btn-primary" onclick="downloadFile('${currentPath}','${item.name}')">Download</button>
         <button class="btn btn-sm btn-info" onclick="triggerUpdateFile('${fullPath}',${item.version})">Update Content</button>
         <button class="btn btn-sm btn-secondary" onclick="renameItem('file','${fullPath}','${item.name}',${item.version})">Rename</button>`;

        tbody.innerHTML += `<tr>
      <td><input type="checkbox" class="file-select-cb" data-path="${fullPath}" data-type="${item.type}"></td>
      <td>${icon}</td>
      <td>${nameLink}</td>
      <td>${size}</td>
      <td>${date}</td>
      <td>${actions}</td>
    </tr>`;
    });
}

function getFileIcon(name, type) {
    if (type === "directory") return "📁";
    const ext = name.split(".").pop()?.toLowerCase();
    const iconMap = {
        pdf: "📄",
        doc: "📝",
        docx: "📝",
        xls: "📊",
        xlsx: "📊",
        jpg: "🖼️",
        jpeg: "🖼️",
        png: "🖼️",
        gif: "🖼️",
        svg: "🖼️",
        mp4: "🎬",
        avi: "🎬",
        mov: "🎬",
        mp3: "🎵",
        wav: "🎵",
        zip: "📦",
        rar: "📦",
        "7z": "📦",
        txt: "📃",
        md: "📃",
        js: "📜",
        ts: "📜",
        py: "📜",
        cs: "📜",
        html: "🌐",
        css: "🎨",
        json: "📋",
    };
    return iconMap[ext] || "📄";
}

function formatSize(bytes) {
    if (!bytes) return "0 B";
    const units = ["B", "KB", "MB", "GB", "TB"];
    const i = Math.floor(Math.log(bytes) / Math.log(1024));
    return (bytes / Math.pow(1024, i)).toFixed(1) + " " + units[i];
}

async function handleFileSelect(event) {
    const files = Array.from(event.target.files);
    if (!files || files.length === 0) return;
    for (const file of files) {
        await uploadFile(file);
    }
    event.target.value = ""; // Reset input
}

async function uploadFile(file) {
    clearError();
    try {
        // 1. Get SAS URL from API
        const res = await fetch(`${API_BASE}/v1/api/files`, {
            method: "POST",
            headers: { ...authHeaders(), "Content-Type": "application/json" },
            body: JSON.stringify({
                path: currentPath,
                fileName: file.name,
                contentType: file.type || "application/octet-stream",
            }),
        });

        const data = await res.json();
        if (!res.ok) {
            throw new Error(
                data.message ||
                    data.error ||
                    "Failed to request upload SAS URL.",
            );
        }

        const { uploadUrl } = data;

        // 2. Upload directly to Azure Storage via SAS URL
        const uploadRes = await fetch(uploadUrl, {
            method: "PUT",
            headers: {
                "x-ms-blob-type": "BlockBlob",
                "Content-Type": file.type || "application/octet-stream",
            },
            body: file,
        });

        if (!uploadRes.ok) {
            throw new Error(
                `Direct Azure upload failed with status ${uploadRes.status}`,
            );
        }

        // 3. Notify API server of completed upload
        const notifyRes = await fetch(`${API_BASE}/v1/api/files/notify-created`, {
            method: "POST",
            headers: {
                ...authHeaders(),
                "Content-Type": "application/json",
            },
            body: JSON.stringify({
                blobName: data.blobName,
                fileName: file.name,
                sizeBytes: file.size || 0,
                contentType: file.type || "application/octet-stream",
            }),
        });

        if (!notifyRes.ok) {
            const notifyData = await notifyRes.json();
            throw new Error(
                notifyData.message || notifyData.error || "Failed to register uploaded file.",
            );
        }

        // 4. Reload directory to show updated listing
        loadDirectory(currentPath);
    } catch (err) {
        showError(err.message);
    }
}

async function downloadFile(path, name) {
    clearError();
    try {
        const res = await fetch(
            `${API_BASE}/v1/api/file?path=${encodeURIComponent(path)}&name=${encodeURIComponent(name)}`,
            { headers: authHeaders() },
        );
        const data = await res.json();
        if (!res.ok) {
            throw new Error(
                data.message || data.error || "Failed to get download URL.",
            );
        }
        window.open(data.downloadUrl, "_blank");
    } catch (err) {
        showError(err.message);
    }
}

function openModal(title, label, defaultValue, onSubmit) {
    document.getElementById("custom-modal").style.display = "flex";
    document.getElementById("modal-title").innerText = title;
    document.getElementById("modal-label").innerText = label;
    const input = document.getElementById("modal-input");
    input.value = defaultValue || "";
    input.focus();

    const submitBtn = document.getElementById("modal-submit-btn");
    submitBtn.onclick = async () => {
        const val = input.value.trim();
        if (!val) return;
        closeModal();
        await onSubmit(val);
    };
}

function closeModal() {
    document.getElementById("custom-modal").style.display = "none";
}

function showNewFolderDialog() {
    openModal("Create New Folder", "Folder Name", "", async (folderName) => {
        clearError();
        try {
            const res = await fetch(`${API_BASE}/v1/api/directory`, {
                method: "POST",
                headers: {
                    ...authHeaders(),
                    "Content-Type": "application/json",
                },
                body: JSON.stringify({ path: currentPath, name: folderName }),
            });

            const data = await res.json();
            if (!res.ok) {
                throw new Error(
                    data.message || data.error || "Failed to create folder.",
                );
            }

            loadDirectory(currentPath);
        } catch (err) {
            showError(err.message);
        }
    });
}

function renameItem(type, path, currentName, version) {
    openModal("Rename Item", "New Name", currentName, async (newName) => {
        if (newName === currentName) return;

        clearError();
        try {
            if (type === "directory") {
                const res = await fetch(`${API_BASE}/v1/api/directory`, {
                    method: "PUT",
                    headers: {
                        ...authHeaders(),
                        "Content-Type": "application/json",
                    },
                    body: JSON.stringify({ path, name: newName }),
                });
                const data = await res.json();
                if (!res.ok)
                    throw new Error(
                        data.message ||
                            data.error ||
                            "Failed to rename directory.",
                    );
            } else {
                const res = await fetch(`${API_BASE}/v1/api/file`, {
                    method: "PUT",
                    headers: {
                        ...authHeaders(),
                        "Content-Type": "application/json",
                    },
                    body: JSON.stringify({
                        path,
                        name: newName,
                        isRewriting: false,
                        version,
                    }),
                });
                const data = await res.json();
                if (!res.ok)
                    throw new Error(
                        data.message || data.error || "Failed to rename file.",
                    );
            }

            loadDirectory(currentPath);
        } catch (err) {
            showError(err.message);
        }
    });
}

async function deleteDirectory(path) {
    if (!confirm(`Delete directory '${path}' and all its contents?`)) return;

    clearError();
    try {
        const res = await fetch(
            `${API_BASE}/v1/api/directory?path=${encodeURIComponent(path)}`,
            {
                method: "DELETE",
                headers: authHeaders(),
            },
        );

        const data = await res.json();
        if (!res.ok)
            throw new Error(
                data.message || data.error || "Failed to delete directory.",
            );

        loadDirectory(currentPath);
    } catch (err) {
        showError(err.message);
    }
}

async function deleteSelected() {
    const checkedBoxes = Array.from(
        document.querySelectorAll(".file-select-cb:checked"),
    );
    if (checkedBoxes.length === 0) {
        alert("Please select at least one file to delete.");
        return;
    }

    const selectedFilePaths = checkedBoxes
        .filter((cb) => cb.dataset.type === "file")
        .map((cb) => cb.dataset.path);

    if (selectedFilePaths.length === 0) {
        alert(
            "For directory deletion, please click the Delete button next to the directory.",
        );
        return;
    }

    if (!confirm(`Delete ${selectedFilePaths.length} selected file(s)?`))
        return;

    clearError();
    try {
        const res = await fetch(`${API_BASE}/v1/api/files`, {
            method: "DELETE",
            headers: { ...authHeaders(), "Content-Type": "application/json" },
            body: JSON.stringify({ paths: selectedFilePaths }),
        });

        const data = await res.json();
        if (!res.ok)
            throw new Error(
                data.message ||
                    data.error ||
                    "Failed to delete selected files.",
            );

        loadDirectory(currentPath);
    } catch (err) {
        showError(err.message);
    }
}

function toggleAll(selectAllCheckbox) {
    const checkboxes = document.querySelectorAll(".file-select-cb");
    checkboxes.forEach((cb) => (cb.checked = selectAllCheckbox.checked));
}

let pendingUpdatePath = null;
let pendingUpdateVersion = null;

function triggerUpdateFile(path, version) {
    pendingUpdatePath = path;
    pendingUpdateVersion = version;
    const fileInput = document.getElementById("update-file-input");
    if (fileInput) {
        fileInput.value = "";
        fileInput.click();
    }
}

async function handleFileUpdate(event) {
    const file = event.target.files[0];
    if (!file || !pendingUpdatePath) return;

    clearError();
    try {
        // 1. Request rewrite upload URL from API
        const res = await fetch(`${API_BASE}/v1/api/file`, {
            method: "PUT",
            headers: {
                ...authHeaders(),
                "Content-Type": "application/json",
            },
            body: JSON.stringify({
                path: pendingUpdatePath,
                isRewriting: true,
                version: pendingUpdateVersion,
            }),
        });

        const data = await res.json();
        if (!res.ok) {
            throw new Error(
                data.message || data.error || "Failed to get rewrite upload URL.",
            );
        }

        // 2. Direct upload content to Azurite via SAS URL
        const uploadRes = await fetch(data.uploadUrl, {
            method: "PUT",
            headers: {
                "x-ms-blob-type": "BlockBlob",
                "Content-Type": file.type || "application/octet-stream",
            },
            body: file,
        });

        if (!uploadRes.ok) {
            throw new Error(
                `Failed to upload blob content to storage (Status ${uploadRes.status}).`,
            );
        }

        // 3. Notify API of completed upload
        const fileName = pendingUpdatePath.split("/").pop();
        const notifyRes = await fetch(`${API_BASE}/v1/api/files/notify-created`, {
            method: "POST",
            headers: {
                ...authHeaders(),
                "Content-Type": "application/json",
            },
            body: JSON.stringify({
                blobName: data.blobName || "",
                fileName: fileName,
                sizeBytes: file.size || 0,
                contentType: file.type || "application/octet-stream",
            }),
        });

        if (!notifyRes.ok) {
            const notifyData = await notifyRes.json();
            throw new Error(
                notifyData.message ||
                    notifyData.error ||
                    "Failed to update file record.",
            );
        }

        loadDirectory(currentPath);
    } catch (err) {
        showError(err.message);
    } finally {
        pendingUpdatePath = null;
        pendingUpdateVersion = null;
    }
}
