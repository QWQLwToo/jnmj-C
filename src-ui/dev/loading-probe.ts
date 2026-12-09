// Dev-only geometry regression on the actual React pages and host fixture.
// legacySvgSize reproduces the old global 18px SVG rule; it is not a B1 build.
export async function probeLoading({ legacySvgSize = false } = {}) {
  const host = window as unknown as { __fixture?: { state: any; patch(value: any): void }; __updateFixture?: { set(value: any): void } };
  const patch = (text: string) => {
    if (host.__fixture?.state.main) host.__fixture.patch({ main: { ...host.__fixture.state.main, text, status: text } });
    else if (host.__updateFixture) host.__updateFixture.set({ message: text });
  };
  let legacy: HTMLStyleElement | undefined;
  if (legacySvgSize) {
    legacy = document.createElement("style");
    legacy.textContent = ".loading-indicator-slot > .spinner > svg { width:18px!important;height:18px!important; }";
    document.head.append(legacy);
  }
  try {
    patch("正在连接");
    await new Promise(resolve => setTimeout(resolve, 250));
    const spinner = document.querySelector<HTMLElement>(".loading-indicator-slot > .spinner");
    if (!spinner) throw Error("Missing actual page loading indicator");
    const points: { elapsed: number; x: number; y: number; offset: number; tx: number; ty: number; angle: number }[] = [];
    const started = performance.now(); let changed = false;
    while (true) {
      await new Promise(requestAnimationFrame);
      const elapsed = performance.now() - started;
      if (points.length && elapsed - points.at(-1)!.elapsed < 15) continue;
      if (!changed && elapsed > 250) { changed = true; patch("正在连接渠道并获取登录状态，请稍候。".repeat(12)); }
      const graphic = spinner.querySelector("svg")!.getBoundingClientRect(), box = spinner.getBoundingClientRect();
      const matrix = new DOMMatrix(getComputedStyle(spinner).transform);
      points.push({ elapsed, x: graphic.x + graphic.width / 2, y: graphic.y + graphic.height / 2,
        offset: Math.hypot(graphic.x + graphic.width / 2 - box.x - box.width / 2, graphic.y + graphic.height / 2 - box.y - box.height / 2),
        tx: matrix.e, ty: matrix.f, angle: Math.atan2(matrix.b, matrix.a) });
      if (elapsed >= 1100) break;
    }
    const dx = Math.max(...points.map(p => p.x)) - Math.min(...points.map(p => p.x));
    const dy = Math.max(...points.map(p => p.y)) - Math.min(...points.map(p => p.y));
    const offset = Math.max(...points.map(p => p.offset));
    const angles = new Set(points.map(p => p.angle.toFixed(2))).size;
    const reduced = document.documentElement.dataset.reduceMotion === "true";
    const translation = Math.max(...points.map(p => Math.abs(p.tx) + Math.abs(p.ty)));
    return { url: location.href, legacySvgSize, motion: document.documentElement.dataset.motion, reduced,
      dx, dy, offset, angles, translation, durationMs: points.at(-1)!.elapsed,
      pass: dx <= .5 && dy <= .5 && offset <= .5 && translation <= .01 && (reduced ? angles === 1 : angles >= 8),
      horizontalOverflow: document.documentElement.scrollWidth > innerWidth, points };
  } finally { legacy?.remove(); }
}
