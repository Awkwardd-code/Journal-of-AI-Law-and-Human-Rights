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

const storyCarousel = document.getElementById("aboutStoryCarousel");

if (storyCarousel) {
    const storyCount = storyCarousel.querySelectorAll(".carousel-item").length;
    const currentStory = storyCarousel.querySelector("[data-story-current]");
    const storyProgress = storyCarousel.querySelector("[data-story-progress]");

    storyCarousel.addEventListener("slide.bs.carousel", (event) => {
        const currentIndex = event.to + 1;
        if (currentStory) {
            currentStory.textContent = String(currentIndex).padStart(2, "0");
        }
        if (storyProgress && storyCount > 0) {
            storyProgress.style.width = `${(currentIndex / storyCount) * 100}%`;
        }
    });
}

document.querySelectorAll("[data-contact-inquiry]").forEach((link) => {
    link.addEventListener("click", () => {
        const inquiryType = document.getElementById("InquiryType");
        if (inquiryType instanceof HTMLSelectElement) {
            inquiryType.value = link.dataset.contactInquiry || "";
        }
    });
});

const contactMessage = document.querySelector("[data-message-input]");
const contactMessageCount = document.querySelector("[data-message-count]");

if (contactMessage instanceof HTMLTextAreaElement && contactMessageCount) {
    const updateMessageCount = () => {
        contactMessageCount.textContent = String(contactMessage.value.length);
    };
    contactMessage.addEventListener("input", updateMessageCount);
    updateMessageCount();
}

const faqSearch = document.querySelector("[data-faq-search]");
const faqItems = Array.from(document.querySelectorAll("[data-faq-item]"));
const faqEmptyState = document.querySelector("[data-faq-empty]");
let activeFaqCategory = "all";

const filterFaqItems = () => {
    const searchTerm = faqSearch instanceof HTMLInputElement
        ? faqSearch.value.trim().toLocaleLowerCase()
        : "";
    let visibleCount = 0;

    faqItems.forEach((item) => {
        const categoryMatches = activeFaqCategory === "all" ||
            item.dataset.category === activeFaqCategory;
        const textMatches = !searchTerm ||
            (item.dataset.search || "").includes(searchTerm);
        const isVisible = categoryMatches && textMatches;
        item.hidden = !isVisible;
        if (isVisible) {
            visibleCount += 1;
        }
    });

    if (faqEmptyState) {
        faqEmptyState.hidden = visibleCount > 0;
    }
};

if (faqSearch instanceof HTMLInputElement && faqItems.length > 0) {
    faqSearch.addEventListener("input", filterFaqItems);
}

document.querySelectorAll("[data-faq-filter]").forEach((button) => {
    button.addEventListener("click", () => {
        activeFaqCategory = button.dataset.faqFilter || "all";
        document.querySelectorAll("[data-faq-filter]").forEach((filterButton) => {
            const isActive = filterButton === button;
            filterButton.classList.toggle("active", isActive);
            filterButton.setAttribute("aria-pressed", String(isActive));
        });
        filterFaqItems();
    });
});

document.querySelectorAll("[data-print-page]").forEach((button) => {
    button.addEventListener("click", () => window.print());
});
