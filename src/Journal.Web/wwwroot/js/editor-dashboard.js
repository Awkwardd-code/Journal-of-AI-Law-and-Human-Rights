document.addEventListener("DOMContentLoaded", function () {
    document.querySelectorAll("[data-editor-tabs]").forEach(function (tabSet) {
        var tabs = Array.from(tabSet.querySelectorAll("[data-editor-tab]"));

        function activateTab(tab, focus) {
            var panelName = tab.getAttribute("data-editor-tab");
            tabs.forEach(function (item) {
                var active = item === tab;
                item.classList.toggle("active", active);
                item.setAttribute("aria-selected", active ? "true" : "false");
                item.tabIndex = active ? 0 : -1;
            });
            tabSet.querySelectorAll("[data-editor-panel]").forEach(function (panel) {
                panel.hidden = panel.getAttribute("data-editor-panel") !== panelName;
            });
            if (focus) tab.focus();
        }

        tabs.forEach(function (tab, index) {
            tab.addEventListener("click", function () {
                activateTab(tab, false);
            });
            tab.addEventListener("keydown", function (event) {
                var nextIndex = index;
                if (event.key === "ArrowRight") nextIndex = (index + 1) % tabs.length;
                else if (event.key === "ArrowLeft") nextIndex = (index - 1 + tabs.length) % tabs.length;
                else if (event.key === "Home") nextIndex = 0;
                else if (event.key === "End") nextIndex = tabs.length - 1;
                else return;
                event.preventDefault();
                activateTab(tabs[nextIndex], true);
            });
        });
    });

    function updateTable(table) {
        var cardBody = table.closest(".editor-card-body");
        if (!cardBody) return;
        var search = cardBody.querySelector("[data-editor-table-search]");
        var term = search ? search.value.trim().toLocaleLowerCase() : "";
        var globalSearch = document.querySelector("[data-editor-global-search]");
        var globalTerm = globalSearch ? globalSearch.value.trim().toLocaleLowerCase() : "";
        var filters = Array.from(cardBody.querySelectorAll(".editor-filter-row select"))
            .map(function (select) { return select.value.trim().toLocaleLowerCase(); })
            .filter(function (value) { return value && value.indexOf("all ") !== 0; });

        table.querySelectorAll("tbody tr").forEach(function (row) {
            var text = row.textContent.toLocaleLowerCase();
            row.hidden = (term && text.indexOf(term) === -1) ||
                (globalTerm && text.indexOf(globalTerm) === -1) ||
                filters.some(function (filter) { return text.indexOf(filter) === -1; });
        });
    }

    document.querySelectorAll("[data-editor-table-search]").forEach(function (input) {
        input.addEventListener("input", function () {
            var body = input.closest(".editor-card-body");
            if (body) body.querySelectorAll(".editor-table").forEach(updateTable);
        });
    });

    document.querySelectorAll(".editor-filter-row select").forEach(function (select) {
        select.addEventListener("change", function () {
            var body = select.closest(".editor-card-body");
            if (body) body.querySelectorAll(".editor-table").forEach(updateTable);
        });
    });

    document.querySelectorAll("[data-editor-sort]").forEach(function (heading) {
        heading.tabIndex = 0;
        heading.setAttribute("role", "button");
        heading.setAttribute("aria-label", "Sort by " + heading.textContent.trim());

        function sortRows() {
            var table = heading.closest("table");
            var body = table && table.tBodies[0];
            if (!body) return;
            var columnIndex = Array.prototype.indexOf.call(heading.parentElement.children, heading);
            var ascending = heading.getAttribute("aria-sort") !== "ascending";
            table.querySelectorAll("thead th[data-editor-sort]").forEach(function (item) {
                if (item !== heading) item.removeAttribute("aria-sort");
            });
            heading.setAttribute("aria-sort", ascending ? "ascending" : "descending");
            Array.from(body.rows)
                .sort(function (left, right) {
                    var leftText = left.cells[columnIndex].textContent.trim();
                    var rightText = right.cells[columnIndex].textContent.trim();
                    return leftText.localeCompare(rightText, undefined, { numeric: true, sensitivity: "base" }) * (ascending ? 1 : -1);
                })
                .forEach(function (row) { body.appendChild(row); });
            updateTable(table);
        }

        heading.addEventListener("click", sortRows);
        heading.addEventListener("keydown", function (event) {
            if (event.key === "Enter" || event.key === " ") {
                event.preventDefault();
                sortRows();
            }
        });
    });

    function updateSelection(table) {
        var rows = Array.from(table.querySelectorAll("[data-editor-select-row]"));
        var checked = rows.filter(function (input) { return input.checked; }).length;
        var selectAll = table.querySelector("[data-editor-select-all]");
        if (selectAll) {
            selectAll.checked = rows.length > 0 && checked === rows.length;
            selectAll.indeterminate = checked > 0 && checked < rows.length;
        }
        var count = document.querySelector("[data-editor-selection-count]");
        if (count) count.textContent = checked ? checked + " sample record" + (checked === 1 ? "" : "s") + " selected. Selection is local to this preview." : "No sample records selected. Selection is local to this preview.";
    }

    document.querySelectorAll("[data-editor-select-all]").forEach(function (selectAll) {
        selectAll.addEventListener("change", function () {
            var table = selectAll.closest("table");
            table.querySelectorAll("[data-editor-select-row]").forEach(function (rowInput) {
                rowInput.checked = selectAll.checked;
            });
            updateSelection(table);
        });
    });

    document.querySelectorAll("[data-editor-select-row]").forEach(function (rowInput) {
        rowInput.addEventListener("change", function () {
            updateSelection(rowInput.closest("table"));
        });
    });

    document.querySelectorAll("[data-editor-column]").forEach(function (columnToggle) {
        columnToggle.addEventListener("change", function () {
            var table = document.querySelector(".editor-table");
            var columnIndex = Number(columnToggle.getAttribute("data-editor-column"));
            if (!table || !Number.isInteger(columnIndex) || columnIndex < 1) return;
            table.querySelectorAll("tr").forEach(function (row) {
                var cell = row.children[columnIndex - 1];
                if (cell) cell.hidden = !columnToggle.checked;
            });
        });
    });

    var globalSearch = document.querySelector("[data-editor-global-search]");
    if (globalSearch) {
        globalSearch.addEventListener("input", function () {
            var term = globalSearch.value.trim().toLocaleLowerCase();
            document.querySelectorAll(".editor-table").forEach(updateTable);
            document.querySelectorAll("[data-editor-searchable]").forEach(function (item) {
                item.hidden = !!term && item.textContent.toLocaleLowerCase().indexOf(term) === -1;
            });
        });
        document.addEventListener("keydown", function (event) {
            if ((event.ctrlKey || event.metaKey) && event.key.toLocaleLowerCase() === "k") {
                event.preventDefault();
                globalSearch.focus();
            }
            if (event.key === "Escape" && document.activeElement === globalSearch) {
                globalSearch.value = "";
                globalSearch.dispatchEvent(new Event("input", { bubbles: true }));
                globalSearch.blur();
            }
        });
    }

    var helpSearch = document.querySelector("[data-editor-help-search]");
    if (helpSearch) {
        helpSearch.addEventListener("input", function () {
            var term = helpSearch.value.trim().toLocaleLowerCase();
            document.querySelectorAll(".editor-help-card, .editor-faq-list details").forEach(function (item) {
                item.hidden = !!term && item.textContent.toLocaleLowerCase().indexOf(term) === -1;
            });
        });
    }

    var messageSearch = document.querySelector("[data-editor-message-search]");
    var messageCategory = document.querySelector("[data-editor-message-category]");
    var messageItems = Array.from(document.querySelectorAll("[data-editor-message-item]"));
    function filterMessages() {
        var term = messageSearch ? messageSearch.value.trim().toLocaleLowerCase() : "";
        var category = messageCategory ? messageCategory.value : "all";
        messageItems.forEach(function (item) {
            var matchesTerm = item.textContent.toLocaleLowerCase().indexOf(term) !== -1;
            var matchesCategory = category === "all" || item.getAttribute("data-message-category") === category;
            item.hidden = !matchesTerm || !matchesCategory;
        });
    }
    if (messageSearch) messageSearch.addEventListener("input", filterMessages);
    if (messageCategory) messageCategory.addEventListener("change", filterMessages);
    messageItems.forEach(function (item) {
        item.addEventListener("click", function () {
            messageItems.forEach(function (conversation) { conversation.classList.toggle("active", conversation === item); });
            var name = document.querySelector("[data-editor-message-name]");
            var record = document.querySelector("[data-editor-message-record]");
            var firstMessage = document.querySelector("[data-editor-message-thread] .editor-message-bubble p:last-of-type");
            if (name) name.textContent = item.getAttribute("data-message-name");
            if (record) record.textContent = "Sample conversation · " + item.getAttribute("data-message-record") + " · " + item.getAttribute("data-message-role");
            if (firstMessage) firstMessage.textContent = item.getAttribute("data-message-preview");
        });
    });
});
