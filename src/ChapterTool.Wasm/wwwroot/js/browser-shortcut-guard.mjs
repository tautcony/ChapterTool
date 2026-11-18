let gestures = new Set();
let installed = false;

const keyNames = new Map([
  ["ArrowUp", "Up"],
  ["ArrowDown", "Down"],
  ["ArrowLeft", "Left"],
  ["ArrowRight", "Right"],
  [" ", "Space"],
]);

export function setGestures(values) {
  gestures = new Set(Array.isArray(values) ? values.filter(value => typeof value === "string") : []);
  if (installed) return;
  installed = true;
  document.addEventListener("keydown", onKeyDown, true);
}

export function shouldPreventBrowserDefault(event, activeGestures = gestures) {
  if (isEditable(event.target)) return false;
  const gesture = formatGesture(event);
  return activeGestures.has(gesture);
}

function onKeyDown(event) {
  if (shouldPreventBrowserDefault(event)) event.preventDefault();
}

function formatGesture(event) {
  const parts = [];
  if (event.ctrlKey) parts.push("Ctrl");
  if (event.altKey) parts.push("Alt");
  if (event.metaKey) parts.push("Meta");
  if (event.shiftKey) parts.push("Shift");
  const key = keyNames.get(event.key) ?? (event.key.length === 1 ? event.key.toUpperCase() : event.key);
  parts.push(key);
  return parts.join("+");
}

function isEditable(target) {
  if (target == null) return false;
  if (target.isContentEditable) return true;
  const tagName = typeof target.tagName === "string" ? target.tagName.toUpperCase() : "";
  if (tagName !== "INPUT" && tagName !== "TEXTAREA" && tagName !== "SELECT") {
    return false;
  }
  const style = typeof getComputedStyle === "function" ? getComputedStyle(target) : target.style ?? {};
  return style.display !== "none"
    && style.visibility !== "hidden"
    && target.getAttribute("aria-hidden") !== "true";
}
