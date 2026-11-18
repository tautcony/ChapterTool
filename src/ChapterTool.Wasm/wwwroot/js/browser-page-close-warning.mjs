const handlerKey = "__chapterToolBeforeUnloadHandler";

export function setDirty(isDirty) {
  const current = window[handlerKey];
  if (isDirty) {
    if (current) return;
    const handler = (event) => {
      event.preventDefault();
      event.returnValue = "";
    };
    window[handlerKey] = handler;
    window.addEventListener("beforeunload", handler);
    return;
  }

  if (current) {
    window.removeEventListener("beforeunload", current);
    delete window[handlerKey];
  }
}
