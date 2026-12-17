(() => {
    const form = document.querySelector("[data-review-form]");
    if (!form) {
        return;
    }

    const saveButton = form.querySelector("[data-save-review-draft]");
    const status = form.querySelector("[data-review-save-status]");
    const issueList = form.querySelector("[data-review-issues]");
    const issueTemplate = document.querySelector("#review-issue-template");
    let revision = 0;
    let savedRevision = 0;
    let saveTimer;
    let saving = false;

    function scheduleSave() {
        revision += 1;
        if (status) {
            status.textContent = "Unsaved changes — saving automatically…";
        }
        window.clearTimeout(saveTimer);
        saveTimer = window.setTimeout(() => saveDraft(), 900);
    }

    async function saveDraft(forceSave = false) {
        if (saving || (!forceSave && revision === savedRevision)) {
            return;
        }

        saving = true;
        const requestRevision = revision;
        if (saveButton) {
            saveButton.disabled = true;
        }
        if (status) {
            status.textContent = "Saving draft…";
        }

        try {
            const response = await fetch(form.dataset.draftUrl, {
                method: "POST",
                body: new FormData(form),
                credentials: "same-origin",
                headers: { Accept: "application/json" }
            });
            const contentType = response.headers.get("content-type") || "";
            if (!response.ok || response.redirected || !contentType.includes("json")) {
                throw new Error("Draft save failed.");
            }

            await response.json();
            savedRevision = requestRevision;
            if (status && revision === requestRevision) {
                status.textContent = `Draft saved at ${new Date().toLocaleTimeString()}.`;
            }
        } catch {
            if (status) {
                status.textContent = "Draft could not be saved. Check your connection and use Save draft to retry.";
            }
        } finally {
            saving = false;
            if (saveButton) {
                saveButton.disabled = false;
            }
            if (revision > savedRevision) {
                window.clearTimeout(saveTimer);
                saveTimer = window.setTimeout(() => saveDraft(), 250);
            }
        }
    }

    function renumberIssues() {
        if (!issueList) {
            return;
        }

        issueList.querySelectorAll("[data-review-issue]").forEach((issue, index) => {
            issue.querySelectorAll("[name]").forEach((field) => {
                field.name = field.name.replace(/Issues\[\d+\]/, `Issues[${index}]`);
            });
            issue.querySelectorAll("[id]").forEach((field) => {
                field.id = field.id.replace(/-\d+$/, `-${index}`);
            });
            issue.querySelectorAll("label[for]").forEach((label) => {
                label.htmlFor = label.htmlFor.replace(/-\d+$/, `-${index}`);
            });
        });
    }

    form.addEventListener("input", scheduleSave);
    form.addEventListener("change", scheduleSave);

    saveButton?.addEventListener("click", () => {
        window.clearTimeout(saveTimer);
        saveDraft(true);
    });

    form.addEventListener("submit", (event) => {
        if (!window.confirm("Submit this review to the editorial team? You cannot edit it after submission.")) {
            event.preventDefault();
        }
    });

    document.querySelector("[data-add-review-issue]")?.addEventListener("click", () => {
        if (!issueList || !issueTemplate) {
            return;
        }

        const nextIndex = issueList.querySelectorAll("[data-review-issue]").length;
        issueList.insertAdjacentHTML("beforeend", issueTemplate.innerHTML.replaceAll("__index__", String(nextIndex)));
        scheduleSave();
    });

    issueList?.addEventListener("click", (event) => {
        const removeButton = event.target.closest("[data-remove-review-issue]");
        if (!removeButton) {
            return;
        }

        removeButton.closest("[data-review-issue]")?.remove();
        renumberIssues();
        scheduleSave();
    });
})();
