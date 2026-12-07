document.addEventListener("DOMContentLoaded", () => {
  const copyBtn = document.getElementById("copy-quickstart");
  if (copyBtn) {
    copyBtn.addEventListener("click", async () => {
      const commands = [
        "dotnet new install OpenERPBuilderKit.Templates",
        "dotnet new openerp -n MyBusinessERP",
        "cd MyBusinessERP",
        "dotnet build",
        "dotnet test"
      ].join("\n");

      try {
        await navigator.clipboard.writeText(commands);
        const original = copyBtn.textContent;
        copyBtn.textContent = "Copied!";
        setTimeout(() => {
          copyBtn.textContent = original;
        }, 1800);
      } catch {
        copyBtn.textContent = "Copy failed";
      }
    });
  }

  const tabButtons = document.querySelectorAll(".tab-btn");
  const tabPanels = document.querySelectorAll(".tab-panel");

  tabButtons.forEach((btn) => {
    btn.addEventListener("click", () => {
      const targetId = btn.getAttribute("data-tab");

      tabButtons.forEach((b) => {
        b.classList.remove("active");
        b.setAttribute("aria-selected", "false");
      });
      tabPanels.forEach((panel) => panel.classList.remove("active"));

      btn.classList.add("active");
      btn.setAttribute("aria-selected", "true");
      const target = document.getElementById(targetId);
      if (target) {
        target.classList.add("active");
      }
    });
  });
});
