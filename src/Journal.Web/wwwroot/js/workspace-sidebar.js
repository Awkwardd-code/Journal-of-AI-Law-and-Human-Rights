document.querySelectorAll("[data-workspace-sidebar-scroll]").forEach((sidebar) => {
    const key = `workspace-sidebar-scroll:${sidebar.dataset.workspaceSidebarScroll}`;
    const savedPosition = sessionStorage.getItem(key);

    if (savedPosition) {
        const [scrollLeft, scrollTop] = savedPosition.split(",").map(Number);
        requestAnimationFrame(() => {
            if (Number.isFinite(scrollLeft)) sidebar.scrollLeft = scrollLeft;
            if (Number.isFinite(scrollTop)) sidebar.scrollTop = scrollTop;
        });
    }

    const savePosition = () => {
        sessionStorage.setItem(key, `${sidebar.scrollLeft},${sidebar.scrollTop}`);
    };

    sidebar.addEventListener("scroll", savePosition, { passive: true });
    sidebar.addEventListener("click", (event) => {
        if (event.target.closest("a[href]")) savePosition();
    });
    window.addEventListener("pagehide", savePosition);
});
