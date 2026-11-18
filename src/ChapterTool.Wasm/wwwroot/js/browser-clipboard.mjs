function clipboardApi() {
  if (!globalThis.isSecureContext || !navigator.clipboard) return null;
  return navigator.clipboard;
}

export async function readText() {
  const clipboard = clipboardApi();
  if (!clipboard || typeof clipboard.readText !== 'function') {
    return 'U';
  }

  try {
    return `A${await clipboard.readText()}`;
  } catch (error) {
    const denied = error?.name === 'NotAllowedError' || error?.name === 'SecurityError';
    return denied ? 'D' : 'U';
  }
}

export async function writeText(value) {
  const clipboard = clipboardApi();
  if (!clipboard || typeof clipboard.writeText !== 'function') {
    return 'U';
  }

  try {
    await clipboard.writeText(value);
    return 'S';
  } catch (error) {
    const denied = error?.name === 'NotAllowedError' || error?.name === 'SecurityError';
    return denied ? 'D' : 'U';
  }
}
