(() => {
    const editors = document.querySelectorAll("[data-profile-image-editor]");

    editors.forEach(editor => {
        const form = editor.closest("form");
        const fileInput = editor.querySelector("[data-profile-image-input]");
        const dropzone = editor.querySelector("[data-profile-image-dropzone]");
        const previewImage = editor.querySelector("[data-profile-image-preview-img]");
        const fallback = editor.querySelector(".workspace-profile-photo-fallback");
        const status = editor.querySelector("[data-profile-image-status]");
        const details = editor.querySelector("[data-profile-image-details]");
        const removeButton = editor.querySelector("[data-profile-image-remove-button]");
        const removeValue = form?.querySelector("[data-profile-image-remove-value]");
        const cancelButton = editor.querySelector("[data-profile-image-cancel]");
        const prompt = editor.querySelector("[data-profile-image-prompt]");
        const saveButton = form?.querySelector(".workspace-profile-save");
        const formStatus = form?.querySelector("[data-profile-form-status]");
        const validationSummary = form?.querySelector(".workspace-profile-validation");

        if (!form || !fileInput || !dropzone || !previewImage || !fallback ||
            !status || !details || !removeValue || !saveButton || !formStatus) {
            return;
        }

        const maximumBytes = Number(editor.dataset.maxFileBytes || 5 * 1024 * 1024);
        let selectedFile = null;
        let previewUrl = null;
        let request = null;

        const setStatus = (message, isError = false) => {
            status.textContent = message;
            status.classList.toggle("is-error", isError);
        };

        const setFormStatus = (message, isError = false) => {
            formStatus.textContent = message;
            formStatus.classList.toggle("is-error", isError);
        };

        const clearPreviewUrl = () => {
            if (previewUrl) {
                URL.revokeObjectURL(previewUrl);
                previewUrl = null;
            }
        };

        const showFallback = () => {
            previewImage.removeAttribute("src");
            previewImage.hidden = true;
            fallback.hidden = false;
        };

        const showSelectedImage = file => {
            clearPreviewUrl();
            selectedFile = file;
            previewUrl = URL.createObjectURL(file);
            previewImage.src = previewUrl;
            previewImage.hidden = false;
            fallback.hidden = true;
            removeValue.value = "false";
            removeButton.hidden = false;
            prompt.innerHTML = "Image selected. <strong>Choose another</strong> to replace it.";
            details.textContent = `${file.name} · ${(file.size / 1024 / 1024).toFixed(2)} MB`;
            setStatus("Preview ready. Save your profile to upload and apply this image.");

            previewImage.onload = () => {
                details.textContent =
                    `${file.name} · ${previewImage.naturalWidth} × ${previewImage.naturalHeight}px`;
            };
            previewImage.onerror = () => {
                setStatus("The selected file could not be previewed; choose another image.", true);
                details.textContent = file.name;
            };
        };

        const showErrors = result => {
            const errors = Array.isArray(result?.errors)
                ? result.errors.filter(error => typeof error === "string" && error.trim())
                : [];
            if (validationSummary) {
                validationSummary.replaceChildren();
                if (errors.length) {
                    const list = document.createElement("ul");
                    errors.forEach(message => {
                        const item = document.createElement("li");
                        item.textContent = message;
                        list.append(item);
                    });
                    validationSummary.append(list);
                }
            }

            const message = errors[0] || result?.message || "Your profile could not be saved. Try again.";
            setFormStatus(message, true);
            setStatus(message, true);
        };

        const submitProfile = () => {
            if (request) {
                return;
            }

            const body = new FormData(form);
            body.delete("profileImage");
            if (selectedFile) {
                body.append("profileImage", selectedFile, selectedFile.name);
            }

            request = new XMLHttpRequest();
            request.open("POST", form.action);
            request.setRequestHeader("Accept", "application/json");
            request.setRequestHeader("X-Requested-With", "XMLHttpRequest");
            request.upload.addEventListener("progress", event => {
                if (event.lengthComputable) {
                    setFormStatus(`Sending profile data and image: ${Math.round(event.loaded * 100 / event.total)}%.`);
                }
            });
            request.addEventListener("load", () => {
                let result = null;
                try {
                    result = JSON.parse(request.responseText);
                } catch {
                    result = null;
                }

                if (request.status >= 200 && request.status < 300 && result?.success) {
                    setFormStatus("Profile saved. Refreshing your workspace image…");
                    window.location.assign(result.redirectUrl || window.location.href);
                    return;
                }

                showErrors(result);
                finishRequest();
            });
            request.addEventListener("error", () => {
                setFormStatus("Connection lost. Reload to confirm whether your changes were saved before retrying.", true);
                finishRequest();
            });
            request.addEventListener("abort", () => {
                setFormStatus("Save interrupted. Reload to confirm whether your changes were saved before retrying.", true);
                finishRequest();
            });

            saveButton.disabled = true;
            removeButton.disabled = true;
            fileInput.disabled = true;
            cancelButton.hidden = false;
            setFormStatus(selectedFile
                ? "Image received. Validating, uploading to Cloudinary, and saving your profile…"
                : "Saving your profile…");
            request.send(body);
        };

        const finishRequest = () => {
            request = null;
            saveButton.disabled = false;
            removeButton.disabled = false;
            fileInput.disabled = false;
            cancelButton.hidden = true;
        };

        fileInput.addEventListener("change", () => {
            const file = fileInput.files?.[0];
            if (!file) {
                return;
            }

            if (!["image/jpeg", "image/png", "image/webp"].includes(file.type)) {
                setStatus("Choose a JPEG, PNG, or WebP image.", true);
                fileInput.value = "";
                return;
            }
            if (file.size === 0 || file.size > maximumBytes) {
                setStatus(`Choose an image up to ${(maximumBytes / 1024 / 1024).toFixed(0)} MB.`, true);
                fileInput.value = "";
                return;
            }

            showSelectedImage(file);
        });

        ["dragenter", "dragover"].forEach(eventName => {
            dropzone.addEventListener(eventName, event => {
                event.preventDefault();
                dropzone.classList.add("is-dragging");
            });
        });

        ["dragleave", "drop"].forEach(eventName => {
            dropzone.addEventListener(eventName, event => {
                event.preventDefault();
                dropzone.classList.remove("is-dragging");
            });
        });

        dropzone.addEventListener("drop", event => {
            const file = event.dataTransfer?.files?.[0];
            if (!file) {
                return;
            }

            if (!["image/jpeg", "image/png", "image/webp"].includes(file.type)) {
                setStatus("Choose a JPEG, PNG, or WebP image.", true);
                return;
            }
            if (file.size === 0 || file.size > maximumBytes) {
                setStatus(`Choose an image up to ${(maximumBytes / 1024 / 1024).toFixed(0)} MB.`, true);
                return;
            }

            fileInput.value = "";
            showSelectedImage(file);
        });

        removeButton?.addEventListener("click", () => {
            selectedFile = null;
            clearPreviewUrl();
            fileInput.value = "";
            removeValue.value = "true";
            details.textContent = "";
            showFallback();
            removeButton.hidden = true;
            prompt.innerHTML = "Drag and drop a photo here, or <strong>browse</strong>";
            setStatus("Picture marked for removal. Save your profile to apply this change.");
        });

        cancelButton?.addEventListener("click", () => request?.abort());

        form.addEventListener("submit", event => {
            event.preventDefault();
            submitProfile();
        });
    });
})();
