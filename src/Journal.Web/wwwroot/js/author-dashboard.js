document.querySelectorAll("[data-author-wizard]").forEach((wizard) => {
    const panels = Array.from(wizard.querySelectorAll("[data-wizard-panel]"));
    const steps = Array.from(wizard.querySelectorAll("[data-wizard-step]"));
    const progress = wizard.querySelector("[data-wizard-progress]");
    const navigation = wizard.querySelector("[data-wizard-navigation]");
    const backButton = navigation && navigation.querySelector("[data-wizard-back]");
    let activeStep = 0;

    const showStep = (index) => {
        activeStep = Math.max(0, Math.min(index, panels.length - 1));
        panels.forEach((panel, panelIndex) => {
            panel.hidden = panelIndex !== activeStep;
        });
        steps.forEach((step, stepIndex) => {
            step.classList.toggle("active", stepIndex === activeStep);
            step.classList.toggle("complete", stepIndex < activeStep);
            if (stepIndex === activeStep) {
                step.setAttribute("aria-current", "step");
            } else {
                step.removeAttribute("aria-current");
            }
        });
        if (progress) {
            progress.textContent = `Step ${activeStep + 1} of ${panels.length}`;
        }
        if (navigation) {
            navigation.hidden = activeStep === panels.length - 1;
        }
        if (backButton) {
            backButton.disabled = activeStep === 0;
        }
    };

    wizard.querySelectorAll("[data-wizard-next]").forEach((button) => {
        button.addEventListener("click", () => showStep(activeStep + 1));
    });

    wizard.querySelectorAll("[data-wizard-back]").forEach((button) => {
        button.addEventListener("click", () => showStep(activeStep - 1));
    });

    wizard.querySelectorAll("[data-wizard-go]").forEach((button) => {
        button.addEventListener("click", () => showStep(Number(button.dataset.wizardGo)));
    });

    wizard.addEventListener("submit", (event) => {
        for (let index = 0; index < panels.length; index += 1) {
            const invalidControl = panels[index].querySelector(":invalid");
            if (invalidControl) {
                event.preventDefault();
                showStep(index);
                invalidControl.focus();
                invalidControl.reportValidity();
                return;
            }
        }
    });

    const fileInput = wizard.querySelector("[data-manuscript-file]");
    const fileName = wizard.querySelector("[data-manuscript-file-name]");
    if (fileInput && fileName) {
        fileInput.addEventListener("change", () => {
            fileName.textContent = fileInput.files.length
                ? `Selected: ${fileInput.files[0].name}`
                : "No file selected";
        });
    }

    showStep(0);
});

document.querySelectorAll(".author-filter-row, .author-table-tools").forEach((filters) => {
    const body = filters.parentElement;
    const tableRows = Array.from(body.querySelectorAll(".author-table-wrap tbody tr"));
    const listItems = Array.from(body.querySelectorAll(".author-article-list > article, .author-history-list > .author-history-item"));
    const items = tableRows.concat(listItems);

    if (!items.length) {
        return;
    }

    const updateResults = () => {
        const query = (filters.querySelector('input[type="search"]')?.value || "").trim().toLowerCase();
        const selectedFilters = Array.from(filters.querySelectorAll("select"))
            .filter((select) => select.options.length > 0
                && select.options[0].textContent.trim().toLowerCase().startsWith("all ")
                && !/\bdates?\b/i.test(select.options[0].textContent))
            .filter((select) => select.selectedIndex > 0)
            .map((select) => select.value.trim().toLowerCase());

        items.forEach((item) => {
            const text = item.textContent.toLowerCase();
            item.hidden = (query.length > 0 && !text.includes(query))
                || selectedFilters.some((value) => !text.includes(value));
        });
    };

    filters.querySelectorAll('input[type="search"], select').forEach((control) => {
        control.addEventListener(control.tagName === "SELECT" ? "change" : "input", updateResults);
    });
});

document.querySelectorAll("[data-settings-tabs]").forEach((tabs) => {
    const buttons = Array.from(tabs.querySelectorAll("[data-settings-tab]"));
    const panels = Array.from(tabs.querySelectorAll("[data-settings-panel]"));

    buttons.forEach((button) => {
        button.addEventListener("click", () => {
            const selectedTab = button.dataset.settingsTab;
            buttons.forEach((item) => {
                const isSelected = item === button;
                item.classList.toggle("active", isSelected);
                item.setAttribute("aria-selected", String(isSelected));
            });
            panels.forEach((panel) => {
                panel.hidden = panel.dataset.settingsPanel !== selectedTab;
            });
        });
    });
});
