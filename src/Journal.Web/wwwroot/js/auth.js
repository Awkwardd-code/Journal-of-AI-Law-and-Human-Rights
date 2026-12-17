document.querySelectorAll("[data-password-toggle]").forEach((button) => {
    button.addEventListener("click", () => {
        const field = button.closest(".auth-password-control");
        const input = field?.querySelector("input");
        if (!(input instanceof HTMLInputElement)) {
            return;
        }

        const showPassword = input.type === "password";
        input.type = showPassword ? "text" : "password";
        button.textContent = showPassword ? "Hide" : "Show";
        button.setAttribute("aria-label", showPassword ? "Hide password" : "Show password");
        button.setAttribute("aria-pressed", String(showPassword));
    });
});

document.querySelectorAll(".auth-password-control").forEach((field) => {
    field.addEventListener("focusout", (event) => {
        if (event.relatedTarget instanceof Node && field.contains(event.relatedTarget)) {
            return;
        }

        const input = field.querySelector("input");
        const button = field.querySelector("[data-password-toggle]");
        if (!(input instanceof HTMLInputElement) || input.type !== "text") {
            return;
        }

        input.type = "password";
        if (button instanceof HTMLButtonElement) {
            button.textContent = "Show";
            button.setAttribute("aria-label", "Show password");
            button.setAttribute("aria-pressed", "false");
        }
    });
});

document.querySelectorAll("[data-password-strength]").forEach((meter) => {
    const inputId = meter.dataset.strengthFor;
    const input = inputId
        ? document.getElementById(inputId)
        : meter.querySelector("[data-strength-input]");
    const bar = meter.querySelector("[data-strength-bar]");
    const label = meter.querySelector("[data-strength-label]");
    if (!(input instanceof HTMLInputElement) || !bar || !label) {
        return;
    }

    const updateStrength = () => {
        const password = input.value;
        const characterTypes = [
            /[a-z]/.test(password),
            /[A-Z]/.test(password),
            /[0-9]/.test(password),
            /[^A-Za-z0-9]/.test(password)
        ].filter(Boolean).length;
        let score = 0;

        if (password.length >= 8) score += 1;
        if (password.length >= 14) score += 1;
        if (characterTypes >= 2) score += 1;
        if (characterTypes >= 3) score += 1;

        const levels = [
            { name: "Empty", width: "0%", key: "" },
            { name: "Weak", width: "25%", key: "weak" },
            { name: "Fair", width: "50%", key: "fair" },
            { name: "Good", width: "75%", key: "good" },
            { name: "Strong", width: "100%", key: "strong" }
        ];
        const level = password.length === 0 ? levels[0] : levels[Math.max(1, score)];
        label.textContent = level.name;
        bar.style.width = level.width;
        bar.dataset.level = level.key;
        bar.setAttribute("aria-valuenow", String(Math.round(Number.parseInt(level.width, 10))));
        bar.setAttribute("aria-valuetext", `Estimated strength: ${level.name}`);
    };

    input.addEventListener("input", updateStrength);
    updateStrength();
});

document.querySelectorAll("[data-password-confirm]").forEach((confirmInput) => {
    const sourceId = confirmInput.dataset.passwordSource;
    const passwordInput = sourceId ? document.getElementById(sourceId) : null;
    const message = confirmInput.closest(".auth-field")?.querySelector("[data-match-message]");
    if (!(confirmInput instanceof HTMLInputElement) || !(passwordInput instanceof HTMLInputElement)) {
        return;
    }

    const updateMatch = () => {
        const hasValue = confirmInput.value.length > 0;
        const matches = confirmInput.value === passwordInput.value;
        confirmInput.setCustomValidity(hasValue && !matches ? "Passwords do not match." : "");
        confirmInput.setAttribute("aria-invalid", String(hasValue && !matches));
        if (message) {
            message.textContent = hasValue ? (matches ? "Passwords match." : "Passwords do not match.") : "";
            message.classList.toggle("auth-match-success", hasValue && matches);
        }
    };

    confirmInput.addEventListener("input", updateMatch);
    passwordInput.addEventListener("input", updateMatch);
});

const verificationDialog = document.getElementById("verification-dialog");
let resendCooldownTimer = 0;

const setFeedback = (element, message, isError) => {
    if (!element) {
        return;
    }

    element.textContent = message || "";
    element.hidden = !message;
    element.classList.toggle("auth-status-error", Boolean(message) && isError);
    element.classList.toggle("auth-inline-feedback", Boolean(message) && !isError);
};

const showVerificationDialog = (email, resendAfter) => {
    if (!(verificationDialog instanceof HTMLDialogElement)) {
        return;
    }

    const emailLabel = verificationDialog.querySelector("[data-verification-email]");
    if (emailLabel) {
        emailLabel.textContent = email;
    }
    verificationDialog.querySelectorAll("[data-verification-email-input]").forEach((input) => {
        if (input instanceof HTMLInputElement) {
            input.value = email;
        }
    });
    const codeInput = verificationDialog.querySelector("#verification-code");
    if (codeInput instanceof HTMLInputElement) {
        codeInput.value = "";
    }
    if (!verificationDialog.open) {
        verificationDialog.showModal();
    }
    codeInput?.focus();
    if (resendAfter) {
        setResendCooldown(resendAfter);
    }
};

const setResendCooldown = (resendAfter) => {
    const button = document.querySelector("[data-resend-verification]");
    if (!(button instanceof HTMLButtonElement)) {
        return;
    }

    const until = Date.parse(resendAfter);
    if (!Number.isFinite(until)) {
        return;
    }

    window.clearInterval(resendCooldownTimer);
    const updateButton = () => {
        const remaining = Math.ceil((until - Date.now()) / 1000);
        if (remaining > 0) {
            button.disabled = true;
            button.dataset.cooldownActive = "true";
            button.textContent = `Resend in ${remaining}s`;
            return;
        }

        button.disabled = false;
        button.dataset.cooldownActive = "false";
        button.textContent = "Resend code";
        window.clearInterval(resendCooldownTimer);
    };

    updateButton();
    resendCooldownTimer = window.setInterval(updateButton, 1000);
};

document.querySelector("[data-close-verification]")?.addEventListener("click", () => {
    if (verificationDialog instanceof HTMLDialogElement && verificationDialog.open) {
        verificationDialog.close();
    }
});

document.querySelector("#verification-code")?.addEventListener("input", (event) => {
    const input = event.currentTarget;
    if (input instanceof HTMLInputElement) {
        input.value = input.value.toUpperCase().replace(/[^2-9A-HJ-NP-Z]/g, "").slice(0, 8);
        input.setAttribute("aria-invalid", String(input.value.length > 0 && input.value.length < 8));
    }
});

document.querySelectorAll("[data-auth-form]").forEach((form) => {
    form.addEventListener("submit", async (event) => {
        event.preventDefault();
        if (!(form instanceof HTMLFormElement) || !form.reportValidity()) {
            return;
        }

        const feedback = form.querySelector("[data-auth-feedback]");
        const validationFeedback = form.querySelector("[data-auth-validation-feedback]");
        setFeedback(feedback, "", false);
        setFeedback(validationFeedback, "", true);

        const submitButton = form.querySelector('button[type="submit"]');
        const initialButtonText = submitButton instanceof HTMLButtonElement
            ? submitButton.textContent
            : "";
        if (submitButton instanceof HTMLButtonElement) {
            submitButton.disabled = true;
            submitButton.dataset.initialText = initialButtonText || "";
            submitButton.textContent = "Please wait…";
        }

        try {
            const response = await fetch(form.action, {
                method: "POST",
                body: new FormData(form),
                credentials: "same-origin",
                headers: {
                    "Accept": "application/json",
                    "X-Requested-With": "XMLHttpRequest"
                }
            });
            let result = null;
            try {
                result = await response.json();
            } catch {
                result = null;
            }

            if (!response.ok || !result || result.success !== true) {
                const message = result?.message ||
                    "The account service could not complete this request. Try again later.";
                setFeedback(validationFeedback || feedback, message, true);
                return;
            }

            const formKind = form.dataset.authForm;
            if (formKind === "register") {
                const emailField = form.querySelector('[name="Email"]');
                const email = result.email || (emailField instanceof HTMLInputElement ? emailField.value : "");
                form.querySelectorAll('input[type="password"]').forEach((input) => {
                    if (input instanceof HTMLInputElement) {
                        input.value = "";
                    }
                });
                setFeedback(validationFeedback, "", true);
                showVerificationDialog(email, result.resendAllowedAfterUtc);
                const dialogFeedback = verificationDialog?.querySelector("[data-auth-feedback]");
                setFeedback(dialogFeedback, result.message || "Enter the code sent to your email.", false);
                return;
            }

            if (formKind === "verify-email") {
                window.location.assign(result.redirectUrl || "/");
                return;
            }

            if (formKind === "resend-verification") {
                setFeedback(feedback, result.message, false);
                if (result.resendAllowedAfterUtc) {
                    setResendCooldown(result.resendAllowedAfterUtc);
                }
                return;
            }

            if (formKind === "login" || formKind === "reset-password") {
                window.location.assign(result.redirectUrl || "/");
                return;
            }

            if (formKind === "profile") {
                setFeedback(feedback, result.message || "Your profile was updated.", false);
                return;
            }

            if (formKind === "preferences") {
                window.location.assign(result.redirectUrl || window.location.href);
                return;
            }

            if (formKind === "change-password") {
                window.location.assign(result.redirectUrl || "/Identity/Account/Login");
                return;
            }

            if (formKind === "revoke-session") {
                window.location.reload();
                return;
            }

            if (formKind === "revoke-all-sessions") {
                window.location.assign(result.redirectUrl || "/Identity/Account/Login");
                return;
            }

            setFeedback(feedback, result.message || "Your request was completed.", false);
        } catch {
            setFeedback(
                validationFeedback || feedback,
                "Could not reach the account service. Check your connection and try again.",
                true
            );
        } finally {
            if (submitButton instanceof HTMLButtonElement) {
                const cooldownActive = submitButton.dataset.cooldownActive === "true";
                if (!cooldownActive) {
                    submitButton.disabled = false;
                    submitButton.textContent = submitButton.dataset.initialText || initialButtonText;
                }
            }
        }
    });
});

document.querySelectorAll("[data-reviewer-cv-dropzone]").forEach((dropzone) => {
    const input = dropzone.querySelector("[data-reviewer-cv-input]");
    const fileName = dropzone.querySelector("[data-reviewer-cv-name]");
    if (!(input instanceof HTMLInputElement) || !fileName) {
        return;
    }

    const maximumBytes = Number(dropzone.dataset.maxFileBytes || 10 * 1024 * 1024);
    const supportedExtensions = [".pdf", ".doc", ".docx"];
    const updateFile = (file) => {
        if (!file) {
            fileName.textContent = "No file selected";
            input.setCustomValidity("");
            return;
        }

        const extension = file.name.slice(file.name.lastIndexOf(".")).toLowerCase();
        if (!supportedExtensions.includes(extension) || file.size === 0 || file.size > maximumBytes) {
            const message = file.size > maximumBytes
                ? "Choose a CV file up to 10 MB."
                : "Choose a non-empty PDF, DOC, or DOCX file.";
            input.value = "";
            input.setCustomValidity(message);
            fileName.textContent = message;
            return;
        }

        input.setCustomValidity("");
        fileName.textContent = `${file.name} · ${(file.size / 1024 / 1024).toFixed(2)} MB`;
    };

    input.addEventListener("change", () => updateFile(input.files?.[0]));
    ["dragenter", "dragover"].forEach((eventName) => {
        dropzone.addEventListener(eventName, (event) => {
            event.preventDefault();
            dropzone.classList.add("is-dragging");
        });
    });
    ["dragleave", "drop"].forEach((eventName) => {
        dropzone.addEventListener(eventName, (event) => {
            event.preventDefault();
            dropzone.classList.remove("is-dragging");
        });
    });
    dropzone.addEventListener("drop", (event) => {
        const file = event.dataTransfer?.files?.[0];
        if (!file) {
            return;
        }

        const transfer = new DataTransfer();
        transfer.items.add(file);
        input.files = transfer.files;
        updateFile(file);
    });
});

document.querySelectorAll("[data-auth-preview-action]").forEach((button) => {
    button.addEventListener("click", () => {
        const feedback = button.closest("[data-auth-preview-scope]")?.querySelector("[data-auth-status-feedback]") ||
            button.closest(".auth-status-card")?.querySelector("[data-auth-status-feedback]");
        if (feedback) {
            feedback.textContent = button.dataset.previewMessage ||
                "Frontend preview only. This action was not sent to an authentication service.";
            feedback.hidden = false;
        }
    });
});

document.querySelectorAll("[data-code-inputs]").forEach((group) => {
    const inputs = Array.from(group.querySelectorAll("input"));

    const distributeDigits = (startIndex, value) => {
        const digits = value.replace(/\D/g, "").slice(0, inputs.length - startIndex);
        for (let index = 0; index < digits.length; index += 1) {
            inputs[startIndex + index].value = digits[index];
        }
        const nextInput = inputs[Math.min(startIndex + digits.length, inputs.length - 1)];
        nextInput?.focus();
    };

    inputs.forEach((input, index) => {
        input.addEventListener("input", () => {
            const value = input.value.replace(/\D/g, "");
            if (value.length > 1) {
                distributeDigits(index, value);
                return;
            }
            input.value = value;
            if (value && index < inputs.length - 1) {
                inputs[index + 1].focus();
            }
        });

        input.addEventListener("keydown", (event) => {
            if (event.key === "Backspace" && !input.value && index > 0) {
                inputs[index - 1].focus();
            } else if (event.key === "ArrowLeft" && index > 0) {
                inputs[index - 1].focus();
            } else if (event.key === "ArrowRight" && index < inputs.length - 1) {
                inputs[index + 1].focus();
            }
        });

        input.addEventListener("paste", (event) => {
            const pastedText = event.clipboardData?.getData("text") || "";
            if (pastedText) {
                event.preventDefault();
                distributeDigits(index, pastedText);
            }
        });
    });

    const verifyButton = group.closest(".auth-code-card")?.querySelector("[data-code-preview-submit]");
    const feedback = group.closest(".auth-code-card")?.querySelector("[data-code-feedback]");
    verifyButton?.addEventListener("click", () => {
        const complete = inputs.length === 6 && inputs.every((input) => /^\d$/.test(input.value));
        if (feedback) {
            feedback.textContent = complete
                ? "Frontend preview only. The code was not sent or verified."
                : "Enter all six digits to preview the verification form.";
            feedback.hidden = false;
            feedback.classList.toggle("auth-status-error", !complete);
            feedback.classList.toggle("auth-inline-feedback", complete);
        }
        if (!complete) {
            inputs.find((input) => !/^\d$/.test(input.value))?.focus();
        }
    });
});
