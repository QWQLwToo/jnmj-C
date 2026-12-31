import { useLayoutEffect, useRef, useState } from "react";
import { Alert, Button, Modal, ProgressBar } from "@heroui/react";
import { CircleCheck } from "@gravity-ui/icons";
import { motionEnabled, send, useHost } from "./bridge";
import { LoadingIndicator } from "./LoadingIndicator";

export default function MainPanel() {
  const { main: current, animations, authSession } = useHost();
  const [lastLogin, setLastLogin] = useState<typeof current>(null);
  const currentIsLogin = current?.kind === "qr" || current?.kind === "web";
  const exiting = !currentIsLogin && current?.kind !== "close" && Boolean(lastLogin);
  const main = exiting ? lastLogin : current;
  useLayoutEffect(() => {
    if (currentIsLogin || current?.kind === "close") {
      setLastLogin(currentIsLogin ? current : null);
      return;
    }
    if (!lastLogin) return;
    const timer = setTimeout(() => {
      setLastLogin(null);
      send("main.exited", { mainId: lastLogin.id });
    }, motionEnabled(animations) ? 170 : 0);
    return () => clearTimeout(timer);
  }, [current, currentIsLogin, lastLogin, animations]);
  const viewport = useRef<HTMLDivElement>(null);
  const command = (action: string) => send(`main.${action}`, { mainId: main?.id });
  const webEntrance = useRef(0);
  useLayoutEffect(() => {
    if (current?.kind === "web") webEntrance.current = performance.now() + (motionEnabled(animations) ? 215 : 0);
  }, [current?.kind, animations]);
  useLayoutEffect(() => {
    const element = viewport.current;
    if (!element || main?.kind !== "web" || exiting) return;
    let previous = "";
    const measure = () => {
      if (performance.now() < webEntrance.current) return;
      const r = element.getBoundingClientRect();
      const rect = { x: r.left, y: r.top, width: r.width, height: r.height };
      const value = JSON.stringify(rect);
      if (previous !== value) { previous = value; send("main.web-viewport", { mainId: main.id, ...rect }); }
    };
    const observer = new ResizeObserver(measure); observer.observe(element);
    const dialog = element.closest("[role=dialog]");
    dialog?.querySelectorAll(".modal__header,.modal__footer").forEach(node => observer.observe(node));
    measure();
    const settled = setTimeout(measure, Math.max(0, webEntrance.current - performance.now()) + 1);
    document.addEventListener("scroll", measure, true);
    window.addEventListener("resize", measure);
    return () => { clearTimeout(settled); observer.disconnect(); document.removeEventListener("scroll", measure, true); window.removeEventListener("resize", measure); };
  }, [main?.id, main?.kind, main?.loading, main?.retry, main?.width, main?.height, main?.title, exiting, animations]);
  if (!main) return null;
  const failure = main.retry;
  const actions = <>
    {main.retry && <Button onPress={() => command("retry")}>重新连接</Button>}
    {main.safeRetry && <Button variant="secondary" onPress={() => command("safe-retry")}>不加载外部脚本重试</Button>}
    {main.diagnostics && <Button variant="ghost" onPress={() => command("diagnostics")}>导出诊断</Button>}
  </>;
  if (main.kind === "loading" || main.kind === "popup") return <section className="main-loading" aria-label={main.title}>
    <div className="main-loading-content">
      <LoadingIndicator label="正在加载" active={main.loading} />
      <h1>{main.title}</h1>
      {failure ? <Alert status="danger"><Alert.Indicator /><Alert.Content><Alert.Title>连接暂时不可用</Alert.Title><Alert.Description>{main.text}</Alert.Description></Alert.Content></Alert>
        : <p role="status">{main.text}</p>}
      <div className="main-state-actions">{actions}{main.kind === "popup" && <Button variant="secondary" onPress={() => command("cancel")}>返回游戏</Button>}</div>
    </div>
  </section>;
  return <Modal key={main.kind} isOpen onOpenChange={open => { if (!open && !exiting) command("cancel"); }}>
    <Modal.Backdrop className="main-state-backdrop" data-closing={exiting || undefined}>
      <Modal.Container placement="center" scroll="inside" size={main.kind === "web" ? "lg" : "sm"}>
        <Modal.Dialog className={`main-state-dialog main-state-${main.kind}`} style={main.kind === "web" ? { width: `min(${main.width}px, calc(100vw - 32px))` } : undefined}>
          <Modal.CloseTrigger aria-label="取消并返回" />
          <Modal.Header><Modal.Heading>{main.title}</Modal.Heading></Modal.Header>
          <Modal.Body>
            {!exiting && (authSession?.phase === "ready" || authSession?.phase === "failed") && authSession.message && <p role="status" className="auth-session-summary">{authSession.message}</p>}
            {main.kind === "close" ? <p>{main.text}</p> : main.kind === "qr" ? <div className="qr-state-content">
              <div className="qr-image-frame">
                {failure ? <Alert status="danger"><Alert.Content><Alert.Title>二维码暂时不可用</Alert.Title><Alert.Description>{main.text}</Alert.Description></Alert.Content></Alert>
                  : main.confirmed ? <CircleCheck className="qr-confirmed" aria-label="已扫码" />
                  : main.image ? <img className="qr-image" alt="登录二维码" src={main.image} draggable={false} onError={() => command("qr-image-error")} />
                  : <LoadingIndicator label={main.status || "正在获取二维码"} />}
              </div>
              <strong role="status">{main.status}</strong>
              {!failure && <p>{main.text}</p>}
            </div> : <>
              <div ref={viewport} className="authorization-viewport" style={{ height: `min(${main.height}px, max(120px, calc(100vh - 240px)))` }} aria-label="渠道官方授权网页">
                {main.loading && <div className="authorization-loading"><LoadingIndicator size="md" label="正在连接官方授权页面" /><p role="status">{main.text}</p></div>}
                {failure && <Alert status="danger"><Alert.Indicator /><Alert.Content><Alert.Title>授权页面未能加载</Alert.Title><Alert.Description>{main.text}</Alert.Description></Alert.Content></Alert>}
              </div>
              {main.loading && <ProgressBar isIndeterminate aria-label="官方页面加载进度"><ProgressBar.Track><ProgressBar.Fill /></ProgressBar.Track></ProgressBar>}
            </>}
          </Modal.Body>
          <Modal.Footer>
            <Button variant="secondary" autoFocus={main.kind === "close"} onPress={() => command("cancel")}>取消</Button>
            {main.kind === "close" ? <Button variant="danger-soft" onPress={() => command("confirm")}>关闭窗口</Button>
              : main.retry && <Button onPress={() => command("retry")}>{main.kind === "qr" ? "重新获取二维码" : "重试"}</Button>}
          </Modal.Footer>
        </Modal.Dialog>
      </Modal.Container>
    </Modal.Backdrop>
  </Modal>;
}
