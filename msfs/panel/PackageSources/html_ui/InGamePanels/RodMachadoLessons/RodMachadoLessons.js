// Toolbar panel of the FSX Learning Center: a frame around the instructor's command center page
// (http://127.0.0.1:PORT/?t=TOKEN, served by FsxLearningCenter.Instructor.exe). config.js gives port and token.
class IngamePanelRodMachado extends TemplateElement {
    constructor() {
        super(...arguments);
        this.ingameUi = null;
        this.frame = null;
        this.retry = null;
    }
    url() {
        const c = window.RML_CONFIG || { port: 47317, token: "" };
        // panel=1: the page sizes its text for the screen (Coherent GT does not apply the Windows scaling)
        return "http://127.0.0.1:" + c.port + "/?panel=1&t=" + encodeURIComponent(c.token);
    }
    show() {
        if (this.frame && this.frame.src !== this.url()) this.frame.src = this.url();
    }
    connectedCallback() {
        super.connectedCallback();
        this.ingameUi = this.querySelector("ingame-ui");
        this.frame = document.getElementById("RmlFrame");
        const offline = document.getElementById("RmlOffline");
        // the mouse wheel over the panel must not zoom the MSFS camera (the page scrolls its lists itself)
        this.addEventListener("wheel", (e) => { e.preventDefault(); e.stopPropagation(); }, { passive: false });
        // typing in a field of the page (FSX Learning search): MSFS must not take the letters as key commands while the
        // field has the focus (Coherent FOCUS_INPUT_FIELD / UNFOCUS_INPUT_FIELD, as the toolbar apps do)
        this.inputFocused = false;
        window.addEventListener("message", (e) => {
            const what = e && e.data && e.data.rml;
            if (what === "focus-input") this.focusInput(true);
            else if (what === "blur-input") this.focusInput(false);
        });
        // MSFS 2024 keeps the custom panels hidden until this class goes away
        if (this.ingameUi) this.ingameUi.classList.remove("hide");
        if (this.frame) {
            // the page covers the "not running" text once it loads; it reloads every 10 s while the instructor is away
            this.frame.addEventListener("load", () => { if (offline) offline.style.display = "none"; });
            this.frame.addEventListener("error", () => { if (offline) offline.style.display = "block"; });
        }
        if (this.ingameUi) {
            this.ingameUi.addEventListener("panelActive", () => {
                if (this.ingameUi) this.ingameUi.classList.remove("hide");
                this.show();
                clearInterval(this.retry);
                this.retry = setInterval(() => {
                    if (offline && offline.style.display !== "none" && this.frame) { this.frame.src = ""; this.show(); }
                }, 10000);
            });
            this.ingameUi.addEventListener("panelInactive", () => {
                this.focusInput(false);
                clearInterval(this.retry);
                if (this.frame) this.frame.src = "";
                if (offline) offline.style.display = "block";
            });
        }
    }
    focusInput(on) {
        if (on === this.inputFocused) return;
        this.inputFocused = on;
        try {
            if (on) Coherent.trigger("FOCUS_INPUT_FIELD", "rml-input", "", "", "", false);
            else Coherent.trigger("UNFOCUS_INPUT_FIELD", "rml-input");
        } catch (e) { /* outside MSFS */ }
    }
    disconnectedCallback() {
        this.focusInput(false);
        clearInterval(this.retry);
        super.disconnectedCallback();
    }
}
window.customElements.define("ingamepanel-rodmachado", IngamePanelRodMachado);
checkAutoload();
