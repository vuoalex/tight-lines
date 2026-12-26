/** Moves focus to the new page's <h1>, falling back to <main>. */
export function focusPageHeading(options?: FocusOptions) {
  const target = document.querySelector<HTMLElement>("main h1") ?? document.getElementById("main");
  if (!target) return;
  if (!target.hasAttribute("tabindex")) target.setAttribute("tabindex", "-1");
  target.focus(options);
}
