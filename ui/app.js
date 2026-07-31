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
        if (item.type === "conflict_pair") {
            const local = item.localVersion;
            const cloud = item.cloudVersion;
            const groupId = item.conflictGroupId;
            const displayName = escapeHtml(item.originalFileName || item.name || "Unnamed file");
            const renderVersion = (version, kind, icon, buttonClass, action) => `
                <div class="conflict-card conflict-card-${kind}">
                  <div class="conflict-card-title">${icon} ${kind === "local" ? "Local" : "Cloud"} Version</div>
                  <div class="conflict-detail">File: ${version ? escapeHtml(version.name) : "N/A"}</div>
                  <div class="conflict-detail">Size: ${version ? formatSize(version.sizeBytes) : "—"}</div>
                  <div class="conflict-detail">Modified: ${version ? new Date(version.updatedAt).toLocaleString() : "—"}</div>
                  <button class="btn btn-sm ${buttonClass} conflict-action" ${version ? "" : "disabled"}
                    onclick="submitConflictGroupResolution('${groupId}', '${action}')">✓ Accept ${kind === "local" ? "Local" : "Cloud"} Version</button>
                </div>`;

            tbody.innerHTML += `
              <tr class="conflict-glow">
                <td colspan="6" class="conflict-row-cell">
                  <div class="conflict-row-header">
                    <div><span class="badge badge-conflict">🔒 Active Conflict Pair</span><strong>${displayName}</strong></div>
                    <span class="conflict-hint">Select a version to accept and clean up the other</span>
                  </div>
                  <div class="conflict-grid">
                    ${renderVersion(local, "local", "💻", "btn-success", "LOCAL")}
                    ${renderVersion(cloud, "cloud", "☁️", "btn-primary", "CLOUD")}
                  </div>
                  <div class="conflict-keep-both">
                    <button class="btn btn-sm btn-secondary" onclick="submitConflictGroupResolution('${groupId}', 'BOTH')">📁 Keep Both Files</button>
                  </div>
                </td>
              </tr>`;
            return;
        }

        const icon = getFileIcon(item.name, item.type);
        const size = item.type === "file" ? formatSize(item.sizeBytes) : "—";
        const date = item.updatedAt
            ? new Date(item.updatedAt).toLocaleString()
            : "—";

        const conflictTag = item.isConflict ? ' <span class="badge badge-conflict">🔒 Conflict</span>' : '';
        const nameLink =
            item.type === "directory"
                ? `<a href="#" onclick="loadDirectory('${item.path}')">${item.name}</a>`
                : item.name + conflictTag;

        const fullPath =
            item.type === "file"
                ? (currentPath === "/" ? "/" + item.name : `${currentPath}/${item.name}`)
                : item.path;

        let actions = "";
        if (item.type === "directory") {
            actions = `<button class="btn btn-sm btn-secondary" onclick="renameItem('directory','${item.path}','${item.name}',${item.version})">Rename</button>
         <button class="btn btn-sm btn-danger" onclick="deleteDirectory('${item.path}')">Delete</button>`;
        } else if (item.isConflict) {
            actions = `<button class="btn btn-sm btn-warning" onclick="openConflictModal('${item.id}','${item.name}')">Resolve Conflict</button>
         <button class="btn btn-sm btn-primary" onclick="downloadFile('${currentPath}','${item.name}')">Download</button>`;
        } else {
            actions = `<button class="btn btn-sm btn-primary" onclick="downloadFile('${currentPath}','${item.name}')">Download</button>
         <button class="btn btn-sm btn-info" onclick="triggerUpdateFile('${fullPath}',${item.version})">Update Content</button>
         <button class="btn btn-sm btn-secondary" onclick="renameItem('file','${fullPath}','${item.name}',${item.version})">Rename</button>`;
        }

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

function escapeHtml(value) {
    return String(value)
        .replaceAll("&", "&amp;")
        .replaceAll("<", "&lt;")
        .replaceAll(">", "&gt;")
        .replaceAll('"', "&quot;")
        .replaceAll("'", "&#039;");
}

let activeConflictFileId = null;

function openConflictModal(fileId, fileName) {
    activeConflictFileId = fileId;
    document.getElementById("conflict-modal-desc").innerText = `File '${fileName}' is locked in Conflict state. Please choose a resolution:`;
    document.getElementById("conflict-modal").style.display = "flex";
}

function closeConflictModal() {
    activeConflictFileId = null;
    document.getElementById("conflict-modal").style.display = "none";
}

async function submitConflictResolution(action) {
    if (!activeConflictFileId) return;
    clearError();
    try {
        const res = await fetch(`${API_BASE}/v1/api/file/resolve-conflict`, {
            method: "POST",
            headers: {
                "Content-Type": "application/json",
                ...authHeaders()
            },
            body: JSON.stringify({
                conflictFileId: activeConflictFileId,
                action: action
            })
        });

        const data = await res.json();
        if (!res.ok) {
            throw new Error(data.message || data.error || "Conflict resolution failed.");
        }

        closeConflictModal();
        loadDirectory(currentPath);
    } catch (err) {
        showError(err.message);
    }
}

async function submitConflictGroupResolution(conflictGroupId, acceptedVersion) {
    clearError();
    try {
        const res = await fetch(`${API_BASE}/v1/api/file/resolve-conflict-group`, {
            method: "POST",
            headers: { "Content-Type": "application/json", ...authHeaders() },
            body: JSON.stringify({ conflictGroupId, acceptedVersion }),
        });
        const data = await res.json().catch(() => ({}));
        if (!res.ok) {
            throw new Error(data.message || data.error || "Conflict resolution failed.");
        }
        await loadDirectory(currentPath);
    } catch (err) {
        showError(err.message);
    }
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
    return uploadFileInChunks(file);
}

function showProgressModal(statusText) {
    const modal = document.getElementById("progress-modal");
    if (modal) {
        modal.style.display = "flex";
        document.getElementById("progress-status").innerText = statusText;
        document.getElementById("progress-bar").style.width = "0%";
        document.getElementById("progress-stats").innerText = "Deduplication Stats: Initializing...";
    }
}

function updateProgress(percent, statusText, statsText) {
    const bar = document.getElementById("progress-bar");
    const status = document.getElementById("progress-status");
    const stats = document.getElementById("progress-stats");
    if (bar) bar.style.width = `${Math.min(100, Math.max(0, percent))}%`;
    if (status && statusText) status.innerText = statusText;
    if (stats && statsText) stats.innerText = statsText;
}

function hideProgressModal() {
    const modal = document.getElementById("progress-modal");
    if (modal) modal.style.display = "none";
}

async function uploadFileInChunks(file, uploadContext = null) {
    clearError();
    showProgressModal(`Analyzing '${file.name}' with FastCDC...`);

    try {
        // 1. Read file as ArrayBuffer & perform FastCDC chunking
        const arrayBuffer = await file.arrayBuffer();
        updateProgress(10, `Chunking file (${formatSize(file.size)})...`);
        const chunks = await FastCDC.chunkBuffer(arrayBuffer);
        const hashes = chunks.map((c) => c.hashHex);

        updateProgress(20, `Generated ${chunks.length} block(s). Checking deduplication...`);

        // 2. Request an upload SAS URL for a new file, or use the rewrite SAS
        // URL supplied by the caller for an existing file.
        let uploadUrl = uploadContext?.uploadUrl;
        let blobName = uploadContext?.blobName;
        if (!uploadUrl || !blobName) {
            const sasRes = await fetch(`${API_BASE}/v1/api/files`, {
                method: "POST",
                headers: { ...authHeaders(), "Content-Type": "application/json" },
                body: JSON.stringify({
                    path: currentPath,
                    fileName: file.name,
                    contentType: file.type || "application/octet-stream",
                }),
            });

            const sasData = await sasRes.json();
            if (!sasRes.ok) {
                throw new Error(sasData.message || sasData.error || "Failed to request upload SAS URL.");
            }
            uploadUrl = sasData.uploadUrl;
            blobName = sasData.blobName;
        }

        // 3. Query server for block reconciliation (check missing vs existing)
        const checkRes = await fetch(`${API_BASE}/v1/api/blocks/check`, {
            method: "POST",
            headers: { ...authHeaders(), "Content-Type": "application/json" },
            body: JSON.stringify({ hashes }),
        });

        let missingHashes = [];
        let existingBlockIds = {};
        if (checkRes.ok) {
            const checkData = await checkRes.json();
            missingHashes = checkData.missingHashes || [];
            existingBlockIds = checkData.existingBlockIds || {};
        }

        const missingHashSet = new Set(missingHashes);
        const existingCount = chunks.length - missingHashSet.size;
        const dedupRatio = chunks.length > 0 ? ((existingCount / chunks.length) * 100).toFixed(1) : "0.0";

        let statsMsg = `Blocks: Total ${chunks.length} | Uploading ${missingHashSet.size} | Deduplicated ${existingCount} (${dedupRatio}%)`;
        updateProgress(30, `Uploading blocks to Azure...`, statsMsg);

        // 4. Concurrently upload missing blocks (max 3 concurrent)
        const blockIdList = [];
        const chunksToUpload = [];

        chunks.forEach((chunk) => {
            let blobBlockId;
            if (existingBlockIds[chunk.hashHex]) {
                blobBlockId = existingBlockIds[chunk.hashHex];
            } else {
                // Uniform 44-char base64 block ID derived from hex hash
                blobBlockId = btoa(chunk.hashHex.substring(0, 32));
            }
            blockIdList.push(blobBlockId);

            // Azure keeps uncommitted blocks per blob URL. Even when the
            // server has a block with the same hash, this target blob must
            // receive its own Put Block request before blocklist commit.
            chunksToUpload.push({ chunk, blobBlockId });
        });

        let uploadedCount = 0;
        const totalToUpload = chunksToUpload.length;

        // Concurrent pool execution with concurrency limit 3
        const concurrency = 3;
        const pool = [...chunksToUpload];

        async function worker() {
            while (pool.length > 0) {
                const item = pool.shift();
                if (!item) break;

                const { chunk, blobBlockId } = item;
                const blockUrl = `${uploadUrl}&comp=block&blockid=${encodeURIComponent(blobBlockId)}`;

                let attempts = 0;
                let success = false;
                while (attempts < 3 && !success) {
                    try {
                        attempts++;
                        const putRes = await fetch(blockUrl, {
                            method: "PUT",
                            headers: { "Content-Type": "application/octet-stream" },
                            body: chunk.data,
                        });
                        if (putRes.ok) {
                            success = true;
                        } else {
                            throw new Error(`Status ${putRes.status}`);
                        }
                    } catch (e) {
                        if (attempts >= 3) throw e;
                        await new Promise((r) => setTimeout(r, 500 * attempts));
                    }
                }

                uploadedCount++;
                const progressPct = 30 + Math.floor((uploadedCount / Math.max(1, totalToUpload)) * 50);
                updateProgress(
                    progressPct,
                    `Uploading block ${uploadedCount}/${totalToUpload}...`,
                    statsMsg
                );
            }
        }

        const workers = Array.from({ length: Math.min(concurrency, totalToUpload || 1) }, () => worker());
        await Promise.all(workers);

        // 5. Commit Block List XML
        updateProgress(85, "Committing block list XML to Azure Blob Storage...", statsMsg);
        const xmlBlocks = blockIdList.map((id) => `<Latest>${id}</Latest>`).join("");
        const xmlPayload = `<?xml version="1.0" encoding="utf-8"?><BlockList>${xmlBlocks}</BlockList>`;

        const commitRes = await fetch(`${uploadUrl}&comp=blocklist`, {
            method: "PUT",
            headers: {
                "Content-Type": "application/xml",
                "x-ms-blob-content-type": file.type || "application/octet-stream",
            },
            body: xmlPayload,
        });

        if (!commitRes.ok) {
            throw new Error(`Failed to commit BlockList XML (Status ${commitRes.status}).`);
        }

        // 6. Create/update the FileItem before associating FileBlock records.
        updateProgress(90, "Registering file metadata on server...", statsMsg);
        const notifyRes = await fetch(`${API_BASE}/v1/api/files/notify-created`, {
            method: "POST",
            headers: { ...authHeaders(), "Content-Type": "application/json" },
            body: JSON.stringify({
                blobName,
                fileName: file.name,
                sizeBytes: file.size || 0,
                contentType: file.type || "application/octet-stream",
            }),
        });
        if (!notifyRes.ok) {
            const notifyData = await notifyRes.json().catch(() => ({}));
            throw new Error(notifyData.message || notifyData.error || "Failed to register file metadata.");
        }

        // 7. Now associate the committed Azure block sequence with the file.
        updateProgress(94, "Registering file block sequence on server...", statsMsg);
        const registerRes = await fetch(`${API_BASE}/v1/api/blocks/register`, {
            method: "POST",
            headers: { ...authHeaders(), "Content-Type": "application/json" },
            body: JSON.stringify({
                blobName,
                path: uploadContext?.path || currentPath,
                fileName: file.name,
                blocks: chunks.map((c, idx) => ({
                    hash: c.hashHex,
                    sizeBytes: c.size,
                    blobBlockId: blockIdList[idx],
                    sequenceNumber: idx,
                })),
            }),
        });
        if (!registerRes.ok) {
            const registerData = await registerRes.json().catch(() => ({}));
            throw new Error(registerData.message || registerData.error || "Failed to register file block sequence.");
        }

        updateProgress(100, "Upload completed successfully!", statsMsg);
        setTimeout(() => {
            hideProgressModal();
            loadDirectory(currentPath);
        }, 1000);
    } catch (err) {
        hideProgressModal();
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

        // 2. Use the same FastCDC/Put Block/BlockList pipeline as new files.
        // This ensures updated content receives a fresh file_blocks sequence.
        await uploadFileInChunks(file, {
            uploadUrl: data.uploadUrl,
            blobName: data.blobName || "",
            path: pendingUpdatePath,
        });
    } catch (err) {
        showError(err.message);
    } finally {
        pendingUpdatePath = null;
        pendingUpdateVersion = null;
    }
}
