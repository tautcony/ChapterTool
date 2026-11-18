export function parseLayoutSnapshot(serializedLayout, devicePixelRatio = 1) {
  const snapshot = JSON.parse(serializedLayout);
  if (snapshot === null
      || typeof snapshot !== "object"
      || snapshot.canvas === null
      || typeof snapshot.canvas !== "object"
      || !Array.isArray(snapshot.controls)) {
    throw new TypeError("The browser layout snapshot has an invalid shape.");
  }

  snapshot.canvas.dpr = devicePixelRatio || 1;
  return snapshot;
}

export function findVisibleControlByName(snapshot, name) {
  return snapshot.controls.find(control => control.visible && control.name === name);
}
