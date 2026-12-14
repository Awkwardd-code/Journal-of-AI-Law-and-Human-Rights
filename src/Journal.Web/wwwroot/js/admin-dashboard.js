(() => {
    const body = document.body;
    const menuButton = document.querySelector("[data-admin-menu]");
    const closeButtons = document.querySelectorAll("[data-admin-sidebar-close]");
    const collapseButtons = document.querySelectorAll("[data-admin-collapse]");
    const sidebar = document.getElementById("adminSidebar");
    const toast = document.querySelector("[data-admin-toast]");
    let toastTimer;
    const adminDialog = document.querySelector("[data-admin-dialog]");
    const dialogTitle = adminDialog?.querySelector("[data-admin-dialog-title]");
    const dialogDescription = adminDialog?.querySelector("[data-admin-dialog-description]");
    const dialogBody = adminDialog?.querySelector("[data-admin-dialog-body]");
    const dialogConfirm = adminDialog?.querySelector("[data-admin-dialog-confirm]");
    let activeModal = { kind: "details", target: null };
    let customNavigationItemCount = 0;

    const showToast = (message) => {
        if (!toast) return;
        toast.textContent = message;
        toast.classList.add("visible");
        window.clearTimeout(toastTimer);
        toastTimer = window.setTimeout(() => toast.classList.remove("visible"), 3000);
    };

    const createModalField = (labelText, name, value = "", type = "text") => {
        const label = document.createElement("label");
        label.className = "admin-field";
        label.append(document.createTextNode(labelText));

        const input = document.createElement("input");
        input.type = type;
        input.value = value;
        input.dataset.adminModalField = name;
        label.append(input);
        return label;
    };

    const createModalSelect = (labelText, name, options, selectedValue) => {
        const label = document.createElement("label");
        label.className = "admin-field";
        label.append(document.createTextNode(labelText));

        const select = document.createElement("select");
        select.dataset.adminModalField = name;
        options.forEach((optionText) => {
            const option = document.createElement("option");
            option.value = optionText;
            option.textContent = optionText;
            option.selected = optionText === selectedValue;
            select.append(option);
        });
        label.append(select);
        return label;
    };

    const addModalNote = (message) => {
        const note = document.createElement("div");
        note.className = "admin-modal-note";
        note.textContent = message;
        dialogBody?.append(note);
    };

    const getActionTarget = (control) => control?.closest(
        "[data-admin-nav-item], [data-admin-filter-row], .admin-category-card, .admin-queue-card, .admin-notification-row, .admin-template-row, .admin-media-card, .admin-profile-card");

    const getActionLabel = (control) =>
        control?.dataset.adminModalTitle ||
        control?.getAttribute("aria-label") ||
        control?.textContent.trim() ||
        "Preview action";

    const getModalKind = (control) => {
        if (control?.dataset.adminModalKind) return control.dataset.adminModalKind;
        const label = getActionLabel(control).toLowerCase();
        if (label.includes("edit") || label.includes("change role")) return "item-edit";
        if (label.includes("add") || label.includes("create")) return "item-create";
        if (label.includes("export")) return "export";
        if (label.includes("suspend") || label.includes("mark all") || label.includes("reset")) return "confirm";
        if (label.includes("preview") || label.includes("open") || label.includes("details")) return "details";
        return "preview";
    };

    const targetTitle = (target) =>
        target?.querySelector("[data-admin-nav-label], .admin-table-primary, h3, h2, strong")?.textContent.trim() ||
        target?.dataset.adminItemTitle ||
        "";

    const populateDialog = (control, overrides = {}) => {
        const kind = overrides.kind || getModalKind(control);
        const target = overrides.target || getActionTarget(control);
        const row = target?.closest("tr");
        const cells = row ? Array.from(row.cells) : [];
        const title = overrides.title || {
            "navigation-item": "Edit navigation item",
            "navigation-create": "Add navigation item",
            "user-edit": "Edit user preview",
            "user-role": "Change role preview",
            "user-status": "Change account status",
            "item-edit": "Edit item preview",
            "item-create": "Add item preview",
            "announcement-preview": "Announcement preview",
            export: "Export preview",
            confirm: "Confirm preview action",
            details: "Preview details",
            preview: "Action preview"
        }[kind] || "Action preview";

        activeModal = { kind, target, row };
        if (dialogTitle) dialogTitle.textContent = title;
        if (dialogDescription) {
            dialogDescription.textContent = overrides.description ||
                "This frontend preview does not save changes or modify journal records.";
        }
        if (dialogBody) dialogBody.replaceChildren();

        if (kind === "navigation-item" || kind === "navigation-create") {
            const navigationRow = kind === "navigation-item" ? target : null;
            const label = navigationRow?.querySelector("[data-admin-nav-label]")?.textContent.trim() || "";
            const url = navigationRow?.querySelector("[data-admin-nav-url]")?.textContent.trim() || "/";
            const fields = document.createElement("div");
            fields.className = "admin-modal-form-grid";
            fields.append(
                createModalField("Menu label", "label", label),
                createModalField("Local destination", "url", url)
            );
            dialogBody?.append(fields);
            addModalNote("Changes update this navigation preview only. Use a local path beginning with /.");
        } else if (kind === "user-edit") {
            const profileCard = target?.closest(".admin-profile-card");
            const name = cells[2]?.querySelector("a")?.textContent.trim() ||
                profileCard?.querySelector("h2")?.textContent.trim() || "";
            const email = cells[3]?.textContent.trim() || profileCard?.querySelector(".admin-profile-hero p")?.textContent.trim() || "";
            const role = cells[4]?.textContent.trim() || "Author";
            const status = cells[6]?.textContent.trim() || "Preview only";
            const fields = document.createElement("div");
            fields.className = "admin-modal-form-grid";
            fields.append(
                createModalField("Display name", "name", name),
                createModalField("Email address", "email", email, "email"),
                createModalSelect("Role", "role", ["Administrator", "Editor", "Reviewer", "Author"], role),
                createModalSelect("Account status", "status", ["Active", "Pending", "Suspended"], status === "Preview only" ? "Pending" : status)
            );
            dialogBody?.append(fields);
            addModalNote("Applying updates the visible sample row only. No account data is saved.");
        } else if (kind === "user-role") {
            const currentRole = cells[4]?.textContent.trim() || "Author";
            dialogBody?.append(createModalSelect("Preview role", "role", ["Administrator", "Editor", "Reviewer", "Author"], currentRole));
            addModalNote("Role selection is for preview only; application permissions are unchanged.");
        } else if (kind === "user-status") {
            dialogBody?.append(createModalSelect("Preview status", "status", ["Active", "Pending", "Suspended"], "Pending"));
            addModalNote("Status selection does not suspend or modify any account.");
        } else if (kind === "announcement-preview") {
            const preview = document.createElement("article");
            preview.className = "admin-announcement-preview-card";
            const heading = document.createElement("h3");
            heading.textContent = document.querySelector("[data-admin-announcement-title]")?.value.trim() || "Untitled announcement";
            const description = document.createElement("p");
            description.textContent = document.querySelector("[data-admin-announcement-description]")?.value.trim() || "No announcement description entered.";
            preview.append(heading, description);
            dialogBody?.append(preview);
            addModalNote("This is an unpublished preview. No announcement was created.");
        } else if (kind === "item-edit" || kind === "item-create") {
            const fields = document.createElement("div");
            fields.className = "admin-modal-form-grid";
            fields.append(createModalField("Item name", "title", kind === "item-edit" ? targetTitle(target) : ""));
            fields.append(createModalField("Description", "description", ""));
            dialogBody?.append(fields);
            addModalNote("Applying updates this page preview only. Nothing is published or saved.");
        } else {
            const actionLabel = getActionLabel(control);
            const contextualText = target?.textContent.trim().replace(/\s+/g, " ").slice(0, 280);
            const message = kind === "export"
                ? "Export is unavailable in this frontend preview. No file will be created."
                : kind === "confirm"
                    ? `${actionLabel}. This preview does not perform the requested account or notification action.`
                    : contextualText || `${actionLabel}. This is a preview-only control.`;
            addModalNote(message);
        }

        if (dialogConfirm) {
            dialogConfirm.textContent = ["navigation-item", "navigation-create", "user-edit", "user-role", "user-status", "item-edit", "item-create"].includes(kind)
                ? "Apply preview"
                : "Close";
        }
    };

    const openActionDialog = (control, overrides) => {
        if (!adminDialog?.showModal) {
            showToast("This browser does not support preview dialogs.");
            return;
        }
        populateDialog(control, overrides);
        adminDialog.showModal();
        adminDialog.querySelector("input, select, [data-admin-dialog-confirm]")?.focus();
    };

    const syncNavigationPreview = () => {
        const list = document.querySelector("[data-admin-sortable-list]");
        const preview = document.querySelector("[data-admin-menu-preview]");
        if (!list || !preview) return;

        const links = Array.from(preview.querySelectorAll("[data-admin-nav-link]"));
        const count = document.querySelector("[data-admin-nav-count]");
        const rows = Array.from(list.querySelectorAll("[data-admin-nav-item]"));
        rows.forEach((row) => {
            const key = row.dataset.adminNavKey;
            let link = links.find((item) => item.dataset.adminNavKey === key);
            if (!link) {
                link = document.createElement("a");
                link.dataset.adminNavLink = "";
                link.dataset.adminNavKey = key;
                link.target = "_blank";
                link.rel = "noopener";
            }
            const label = row.querySelector("[data-admin-nav-label]")?.textContent.trim() || "";
            const url = row.querySelector("[data-admin-nav-url]")?.textContent.trim() || "/";
            const toggle = row.querySelector("[data-admin-nav-toggle]");
            link.textContent = label;
            link.href = url;
            link.hidden = toggle?.getAttribute("aria-pressed") !== "true";
            row.classList.toggle("is-hidden-preview", link.hidden);
            preview.append(link);
        });
        if (count) count.textContent = String(rows.length);
    };

    const createNavigationRow = (key, label, url) => {
        const row = document.createElement("div");
        row.className = "admin-sortable-row";
        row.dataset.adminNavItem = "";
        row.dataset.adminNavKey = key;
        row.draggable = true;

        const handle = document.createElement("span");
        handle.className = "admin-drag-handle";
        handle.setAttribute("aria-label", "Drag to reorder");
        handle.textContent = "⠿";

        const name = document.createElement("strong");
        name.dataset.adminNavLabel = "";
        name.textContent = label;

        const destination = document.createElement("code");
        destination.dataset.adminNavUrl = "";
        destination.textContent = url;

        const toggle = document.createElement("button");
        toggle.className = "admin-switch-static is-on";
        toggle.type = "button";
        toggle.dataset.adminNavToggle = "";
        toggle.setAttribute("aria-label", `Hide ${label} in preview`);
        toggle.setAttribute("aria-pressed", "true");

        const edit = document.createElement("button");
        edit.className = "admin-icon-button";
        edit.type = "button";
        edit.dataset.previewAction = "";
        edit.dataset.adminModalKind = "navigation-item";
        edit.setAttribute("aria-label", `Edit ${label}`);
        edit.textContent = "Edit";

        row.append(handle, name, destination, toggle, edit);
        return row;
    };

    const applyDialogPreview = () => {
        const { kind, target, row } = activeModal;
        const values = Object.fromEntries(Array.from(
            dialogBody?.querySelectorAll("[data-admin-modal-field]") || []
        ).map((field) => [field.dataset.adminModalField, field.value.trim()]));

        if (kind === "navigation-item" || kind === "navigation-create") {
            const label = values.label || "";
            const url = values.url || "";
            if (!label || !url.startsWith("/") || url.startsWith("//")) {
                showToast("Enter a label and a local path beginning with /.");
                return;
            }

            if (kind === "navigation-item" && target) {
                const name = target.querySelector("[data-admin-nav-label]");
                const destination = target.querySelector("[data-admin-nav-url]");
                if (name) name.textContent = label;
                if (destination) destination.textContent = url;
                const editButton = target.querySelector("[data-admin-modal-kind='navigation-item']");
                if (editButton) editButton.setAttribute("aria-label", `Edit ${label}`);
                const toggle = target.querySelector("[data-admin-nav-toggle]");
                if (toggle) toggle.setAttribute("aria-label", `${toggle.getAttribute("aria-pressed") === "true" ? "Hide" : "Show"} ${label} in preview`);
            } else {
                const list = document.querySelector("[data-admin-sortable-list]");
                if (list) list.append(createNavigationRow(`custom-${++customNavigationItemCount}`, label, url));
            }
            syncNavigationPreview();
            adminDialog?.close();
            showToast("Navigation preview updated locally; nothing was saved.");
            return;
        }

        if (kind === "item-create" && body.dataset.adminPage === "announcements") {
            const title = values.title || "";
            if (!title) {
                showToast("Enter an announcement title to add its preview.");
                return;
            }

            const list = document.querySelector("[data-admin-announcement-preview-list]");
            if (list) {
                document.querySelector("[data-admin-announcement-empty]")?.remove();
                const card = document.createElement("article");
                card.className = "admin-announcement-preview-card";
                const heading = document.createElement("h3");
                heading.textContent = title;
                const description = document.createElement("p");
                description.textContent = values.description || "No description entered.";
                const badge = document.createElement("span");
                badge.className = "admin-status admin-status-neutral";
                badge.textContent = "Draft · preview only";
                card.append(badge, heading, description);
                list.append(card);
            }

            adminDialog?.close();
            showToast("Announcement preview added locally; nothing was published or saved.");
            return;
        }

        if (kind === "user-edit" && row) {
            const name = row.cells[2]?.querySelector("a");
            const email = row.cells[3];
            const role = row.cells[4]?.querySelector(".admin-role-pill");
            const status = row.cells[6]?.querySelector(".admin-status");
            if (name && values.name) name.textContent = values.name;
            if (email && values.email) email.textContent = values.email;
            if (role && values.role) {
                role.textContent = values.role;
                row.dataset.adminRole = values.role;
            }
            if (status && values.status) {
                status.textContent = values.status;
                row.dataset.adminStatus = values.status;
            }
        } else if ((kind === "user-role" || kind === "user-status") && row) {
            if (kind === "user-role" && row.cells[4]?.querySelector(".admin-role-pill")) {
                row.cells[4].querySelector(".admin-role-pill").textContent = values.role;
                row.dataset.adminRole = values.role;
            }
            if (kind === "user-status" && row.cells[6]?.querySelector(".admin-status")) {
                row.cells[6].querySelector(".admin-status").textContent = values.status;
                row.dataset.adminStatus = values.status;
            }
        } else if (kind === "user-edit" && target?.matches(".admin-profile-card")) {
            const name = target.querySelector(".admin-profile-hero h2");
            const email = target.querySelector(".admin-profile-hero p");
            if (name && values.name) name.textContent = values.name;
            if (email && values.email) email.textContent = values.email;
        } else if (kind === "item-edit" && target) {
            const heading = target.querySelector("h3, h2, .admin-table-primary, strong");
            if (heading && values.title) heading.textContent = values.title;
        }

        adminDialog?.close();
        showToast("Preview updated locally only; no data was saved.");
    };

    adminDialog?.querySelectorAll("[data-admin-dialog-close]").forEach((button) => {
        button.addEventListener("click", () => adminDialog.close());
    });
    dialogConfirm?.addEventListener("click", applyDialogPreview);
    adminDialog?.addEventListener("click", (event) => {
        if (event.target === adminDialog) adminDialog.close();
    });

    document.addEventListener("click", (event) => {
        const control = event.target instanceof Element ? event.target.closest("[data-preview-action]") : null;
        if (!control) return;
        if (control.matches("a")) event.preventDefault();
        openActionDialog(control);
    });

    const sortableList = document.querySelector("[data-admin-sortable-list]");
    let draggedNavigationRow = null;
    sortableList?.addEventListener("dragstart", (event) => {
        const handle = event.target instanceof Element ? event.target.closest(".admin-drag-handle") : null;
        const row = handle?.closest("[data-admin-nav-item]");
        if (!row) {
            event.preventDefault();
            return;
        }
        draggedNavigationRow = row;
        row.classList.add("is-dragging");
        event.dataTransfer.effectAllowed = "move";
        event.dataTransfer.setData("text/plain", row.dataset.adminNavKey);
    });
    sortableList?.addEventListener("dragover", (event) => {
        if (!draggedNavigationRow) return;
        const target = event.target instanceof Element ? event.target.closest("[data-admin-nav-item]") : null;
        if (!target || target === draggedNavigationRow) return;
        event.preventDefault();
        const insertAfter = event.clientY > target.getBoundingClientRect().top + target.offsetHeight / 2;
        sortableList.insertBefore(draggedNavigationRow, insertAfter ? target.nextSibling : target);
        target.classList.add("is-drag-target");
    });
    sortableList?.addEventListener("drop", (event) => {
        if (!draggedNavigationRow) return;
        event.preventDefault();
        syncNavigationPreview();
        showToast("Navigation order changed in this preview only.");
    });
    sortableList?.addEventListener("dragend", () => {
        draggedNavigationRow?.classList.remove("is-dragging");
        sortableList.querySelectorAll(".is-drag-target").forEach((row) => row.classList.remove("is-drag-target"));
        draggedNavigationRow = null;
        syncNavigationPreview();
    });

    document.addEventListener("click", (event) => {
        const toggle = event.target instanceof Element ? event.target.closest("[data-admin-nav-toggle]") : null;
        if (!toggle) return;
        const row = toggle.closest("[data-admin-nav-item]");
        const isVisible = toggle.getAttribute("aria-pressed") !== "true";
        const label = row?.querySelector("[data-admin-nav-label]")?.textContent.trim() || "Navigation item";
        toggle.setAttribute("aria-pressed", String(isVisible));
        toggle.setAttribute("aria-label", `${isVisible ? "Hide" : "Show"} ${label} in preview`);
        toggle.classList.toggle("is-on", isVisible);
        syncNavigationPreview();
        showToast(`${label} ${isVisible ? "shown" : "hidden"} in preview only.`);
    });

    syncNavigationPreview();

    const chartPresets = {
        "6m": {
            labels: ["Apr", "May", "Jun", "Jul", "Aug", "Sep"],
            authors: [12, 15, 13, 22, 18, 27],
            reviewers: [9, 11, 10, 14, 13, 18],
            editors: [4, 5, 4, 8, 7, 10]
        },
        "12m": {
            labels: ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"],
            authors: [8, 11, 9, 15, 13, 20, 18, 25, 22, 29, 26, 34],
            reviewers: [5, 7, 6, 9, 8, 13, 11, 15, 14, 19, 17, 22],
            editors: [2, 3, 3, 4, 5, 6, 5, 8, 7, 10, 9, 12]
        },
        year: {
            labels: ["Q1", "Q2", "Q3", "Q4"],
            authors: [11, 17, 25, 34],
            reviewers: [6, 10, 15, 22],
            editors: [3, 5, 8, 12]
        }
    };

    const chartRange = document.querySelector("[data-admin-chart-range]");
    const chartSvg = document.querySelector(".admin-line-chart");
    const chartLabels = document.querySelector("[data-admin-chart-labels]");

    const chartPath = (values) => values.map((value, index) => {
        const x = Math.round(index * 720 / (values.length - 1));
        const y = Math.round(184 - value * 4.3);
        return `${index === 0 ? "M" : "L"}${x} ${y}`;
    }).join(" ");

    const renderChart = () => {
        if (!chartRange || !chartSvg || !chartLabels) return;
        const preset = chartPresets[chartRange.value];
        if (!preset) return;

        chartLabels.replaceChildren(...preset.labels.map((label) => {
            const tick = document.createElement("span");
            tick.textContent = label;
            return tick;
        }));

        chartSvg.querySelectorAll("[data-admin-series]").forEach((series) => {
            const values = preset[series.dataset.adminSeries];
            if (!values) return;

            const path = chartPath(values);
            series.querySelector("[data-admin-line]")?.setAttribute("d", path);
            series.querySelector("[data-admin-area]")?.setAttribute("d", `${path} L720 184 L0 184 Z`);

            const dots = series.querySelector("[data-admin-dots]");
            if (dots) {
                dots.replaceChildren(...values.map((value, index) => {
                    const circle = document.createElementNS("http://www.w3.org/2000/svg", "circle");
                    circle.setAttribute("cx", String(Math.round(index * 720 / (values.length - 1))));
                    circle.setAttribute("cy", String(Math.round(184 - value * 4.3)));
                    circle.setAttribute("r", "3");
                    return circle;
                }));
            }
        });

        const rangeLabel = chartRange.options[chartRange.selectedIndex].textContent.toLowerCase();
        const caption = document.querySelector("[data-admin-chart-caption]");
        if (caption) caption.textContent = `Illustrative sample for ${rangeLabel} · no journal data`;
        chartSvg.setAttribute("aria-label", `Illustrative author, reviewer, and editor sample trends for ${rangeLabel}; no journal data is connected.`);
    };

    chartRange?.addEventListener("change", renderChart);
    renderChart();

    document.querySelectorAll("[data-admin-series-toggle]").forEach((toggle) => {
        toggle.addEventListener("click", () => {
            const series = chartSvg?.querySelector(`[data-admin-series="${toggle.dataset.adminSeriesToggle}"]`);
            if (!series) return;
            const isVisible = toggle.getAttribute("aria-pressed") !== "true";
            toggle.setAttribute("aria-pressed", String(isVisible));
            series.hidden = !isVisible;
            const status = document.querySelector("[data-admin-chart-status]");
            if (status) {
                const seriesName = toggle.textContent.replace("· sample", "").trim();
                status.textContent = `${seriesName} sample series ${isVisible ? "shown" : "hidden"}.`;
            }
        });
    });

    const closeMobileSidebar = () => {
        body.classList.remove("admin-sidebar-open");
        menuButton?.setAttribute("aria-expanded", "false");
    };

    menuButton?.addEventListener("click", () => {
        const isOpen = body.classList.toggle("admin-sidebar-open");
        menuButton.setAttribute("aria-expanded", String(isOpen));
    });

    closeButtons.forEach((button) => button.addEventListener("click", closeMobileSidebar));

    const setCollapsed = (collapsed) => {
        body.classList.toggle("admin-sidebar-collapsed", collapsed);
        collapseButtons.forEach((button) => {
            button.setAttribute("aria-label", collapsed ? "Expand sidebar" : "Collapse sidebar");
            button.setAttribute("title", collapsed ? "Expand sidebar" : "Collapse sidebar");
        });
        if (window.matchMedia("(min-width: 1200px)").matches) {
            try {
                window.localStorage.setItem("admin-sidebar-collapsed", String(collapsed));
            } catch {
                // The sidebar still works when storage is unavailable.
            }
        }
    };

    try {
        setCollapsed(window.matchMedia("(min-width: 1200px)").matches &&
            window.localStorage.getItem("admin-sidebar-collapsed") === "true");
    } catch {
        setCollapsed(false);
    }

    collapseButtons.forEach((button) => {
        button.addEventListener("click", () => {
            setCollapsed(!body.classList.contains("admin-sidebar-collapsed"));
        });
    });

    window.addEventListener("resize", () => {
        if (window.matchMedia("(min-width: 1200px)").matches) {
            closeMobileSidebar();
        }
    });

    document.addEventListener("keydown", (event) => {
        if (event.key === "Escape") {
            if (adminDialog?.open) {
                adminDialog.close();
                return;
            }
            closeMobileSidebar();
            document.querySelectorAll(".admin-profile-menu[open], .admin-row-menu[open]").forEach((menu) => {
                menu.removeAttribute("open");
            });
        }

        if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
            event.preventDefault();
            document.querySelector(".admin-global-search input")?.focus();
        }
    });

    const filterInputs = document.querySelectorAll("[data-admin-search], [data-admin-filter]");
    const filterRows = document.querySelectorAll("[data-admin-filter-row]");

    const applyFilters = () => {
        const queries = Array.from(document.querySelectorAll("[data-admin-search]"))
            .map((input) => input.value.trim().toLowerCase())
            .filter(Boolean);
        const selectedFilters = Array.from(document.querySelectorAll("[data-admin-filter]"))
            .map((select) => select.value.trim().toLowerCase())
            .filter((filter) => filter && !filter.startsWith("all "));

        filterRows.forEach((row) => {
            const rowText = row.textContent.toLowerCase();
            const matchesQuery = queries.every((query) => rowText.includes(query));
            const matchesFilters = selectedFilters.every((filter) =>
                `${row.dataset.adminRole || ""} ${row.dataset.adminStatus || ""} ${row.dataset.adminCategory || ""}`.toLowerCase().includes(filter));
            row.hidden = !matchesQuery || !matchesFilters;
        });
    };

    filterInputs.forEach((input) => {
        input.addEventListener(input.matches("input") ? "input" : "change", applyFilters);
    });

    document.querySelectorAll("[data-admin-select-all]").forEach((selectAll) => {
        selectAll.addEventListener("change", () => {
            document.querySelectorAll("[data-admin-row-select]").forEach((checkbox) => {
                const row = checkbox.closest("tr");
                if (!row?.hidden) checkbox.checked = selectAll.checked;
            });
            updateBulkSelection();
        });
    });

    const bulkToolbar = document.querySelector("[data-admin-bulk]");
    const selectedCount = document.querySelector("[data-admin-selected-count]");

    const updateBulkSelection = () => {
        const selected = document.querySelectorAll("[data-admin-row-select]:checked").length;
        if (selectedCount) selectedCount.textContent = String(selected);
        if (bulkToolbar) bulkToolbar.hidden = selected === 0;
    };

    document.querySelectorAll("[data-admin-row-select]").forEach((checkbox) => {
        checkbox.addEventListener("change", updateBulkSelection);
    });

    document.querySelector("[data-admin-clear-selection]")?.addEventListener("click", () => {
        document.querySelectorAll("[data-admin-row-select], [data-admin-select-all]").forEach((checkbox) => {
            checkbox.checked = false;
        });
        updateBulkSelection();
    });

    document.querySelectorAll("[data-admin-sort]").forEach((button) => {
        let ascending = true;
        button.addEventListener("click", () => {
            const table = button.closest("table");
            const tbody = table?.querySelector("tbody");
            if (!tbody) return;
            const rows = Array.from(tbody.querySelectorAll("tr[data-admin-filter-row]"));
            rows.sort((a, b) => {
                const left = a.cells[2]?.textContent.trim().toLowerCase() || "";
                const right = b.cells[2]?.textContent.trim().toLowerCase() || "";
                return left.localeCompare(right) * (ascending ? 1 : -1);
            });
            rows.forEach((row) => tbody.appendChild(row));
            ascending = !ascending;
        });
    });

    document.querySelectorAll("[data-admin-tab]").forEach((tab) => {
        tab.addEventListener("click", () => {
            const selectedTab = tab.dataset.adminTab;
            document.querySelectorAll("[data-admin-tab]").forEach((item) => {
                const active = item === tab;
                item.classList.toggle("active", active);
                item.setAttribute("aria-selected", String(active));
            });
            document.querySelectorAll("[data-admin-notification]").forEach((item) => {
                const category = item.dataset.adminNotification;
                const isUnread = item.dataset.read === "unread";
                item.hidden = selectedTab === "all" ? false
                    : selectedTab === "unread" ? !isUnread
                        : category !== selectedTab;
            });
        });
    });

    document.querySelectorAll("[data-admin-preview-control], [data-preview-control]").forEach((control) => {
        control.addEventListener("change", () => {
            showToast("Preview control changed locally; no settings were saved.");
        });
    });

    document.querySelectorAll("[data-admin-preview-form]").forEach((form) => {
        form.addEventListener("submit", (event) => {
            event.preventDefault();
            openActionDialog(null, {
                kind: "preview",
                title: "Preview not saved",
                description: "This form is not connected to account or journal data. Nothing was submitted or saved."
            });
        });
    });

    sidebar?.querySelectorAll("a[href]").forEach((link) => {
        link.addEventListener("click", closeMobileSidebar);
    });
})();
