const navigationDrawer = document.getElementById("mainNavigation");

if (navigationDrawer) {
    navigationDrawer.querySelectorAll("a[href]").forEach((link) => {
        link.addEventListener("click", () => {
            if (window.matchMedia("(max-width: 1199.98px)").matches) {
                bootstrap.Offcanvas.getInstance(navigationDrawer)?.hide();
            }
        });
    });
}
