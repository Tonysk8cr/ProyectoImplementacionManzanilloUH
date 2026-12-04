document.addEventListener("click", (event) => {
    const button = event.target instanceof Element ? event.target.closest("[data-password-toggle]") : null;
    if (!button) return;
    const input = document.getElementById(button.dataset.passwordToggle);
    if (!input || !["password", "text"].includes(input.type)) return;
    const show = input.type === "password";
    input.type = show ? "text" : "password";
    button.textContent = show ? "Ocultar" : "Mostrar";
    button.setAttribute("aria-pressed", String(show));
    const label = button.dataset.passwordToggle === "ConfirmPassword" ? "confirmación de contraseña" : "contraseña";
    button.setAttribute("aria-label", `${show ? "Ocultar" : "Mostrar"} ${label}`);
});

document.querySelector("[data-appointment-filters]")?.addEventListener("input", () => {
    const options = document.querySelector("[data-appointment-options]");
    if (!options) return;
    options.hidden = true;
    options.querySelectorAll("select, button[type='submit']").forEach(control => { control.disabled = true; });
    const note = document.querySelector("[data-appointment-refresh-note]");
    if (note) note.hidden = false;
});

const validationSummary = document.querySelector(".validation-summary-errors");
if (validationSummary) {
    validationSummary.setAttribute("tabindex", "-1");
    validationSummary.focus();
} else {
    document.querySelector(".input-validation-error")?.focus();
}

// Menú móvil: abre/cierra con el botón, se cierra con Escape (devolviendo el foco) o al pasar a escritorio.
const navToggle = document.querySelector("[data-nav-toggle]");
const navMenu = navToggle && document.getElementById(navToggle.getAttribute("aria-controls"));
if (navToggle && navMenu) {
    const setOpen = (open) => {
        navToggle.setAttribute("aria-expanded", String(open));
        navMenu.classList.toggle("is-open", open);
    };
    navToggle.addEventListener("click", () => setOpen(navToggle.getAttribute("aria-expanded") !== "true"));
    document.addEventListener("keydown", (event) => {
        if (event.key === "Escape" && navMenu.classList.contains("is-open")) { setOpen(false); navToggle.focus(); }
    });
    window.matchMedia("(min-width: 992px)").addEventListener("change", (event) => { if (event.matches) setOpen(false); });
}
