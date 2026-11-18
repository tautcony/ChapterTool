export function pick() {
  return new Promise(resolve => {
    const input = document.createElement('input');
    input.type = 'file'; input.id = 'probe-file-input'; input.style.display = 'none';
    input.addEventListener('cancel', () => { input.remove(); resolve(''); }, { once: true });
    input.addEventListener('change', async () => {
      const file = input.files[0];
      if (!file) { input.remove(); resolve(''); return; }
      const bytes = new Uint8Array(await file.arrayBuffer());
      let binary = ''; for (const b of bytes) binary += String.fromCharCode(b);
      input.remove(); resolve(JSON.stringify({name:file.name, base64:btoa(binary)}));
    }, { once: true });
    document.body.append(input); input.click();
  });
}
export function download(name, base64) {
  const bytes = Uint8Array.from(atob(base64), c => c.charCodeAt(0));
  const url = URL.createObjectURL(new Blob([bytes]));
  const a = document.createElement('a'); a.href = url; a.download = name; a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
export function readSettings() { return localStorage.getItem('chaptertool.wasm.settings'); }
export function writeSettings(value) { localStorage.setItem('chaptertool.wasm.settings', value); }
export function ready() { document.documentElement.dataset.probeReady = 'true'; performance.mark('probe-ready'); }

export function renderingMode() { return new URLSearchParams(location.search).get('rendering') || 'webgl'; }
