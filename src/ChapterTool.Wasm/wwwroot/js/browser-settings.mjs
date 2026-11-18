export function readSettings(key) {
  return window.localStorage.getItem(key);
}

export function writeSettings(key, value) {
  window.localStorage.setItem(key, value);
}
