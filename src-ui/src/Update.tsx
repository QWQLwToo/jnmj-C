import { useEffect, useState } from "react";
import { Alert, Button, Card, Chip, Label, Modal, ProgressBar } from "@heroui/react";
import { ChoiceSelect } from "./ChoiceSelect";
import { WindowDock } from "./WindowDock";
import { send, useHost } from "./bridge";

const phases: Record<string, string> = {
  idle: "等待检查", checking: "正在检查", current: "无需更新", available: "发现更新",
  downloading: "正在下载", verifying: "正在校验", cancelling: "正在取消", cancelled: "下载已取消",
  ready: "可以安装", installing: "正在启动安装", "handed-off": "安装已启动", failed: "操作失败", stopped: "任务已停止",
};
const phaseTone: Record<string, "default" | "accent" | "success" | "warning" | "danger"> = {
  idle: "default", checking: "accent", current: "success", available: "warning",
  downloading: "accent", verifying: "accent", cancelling: "warning", cancelled: "warning",
  ready: "success", installing: "accent", "handed-off": "success", failed: "danger", stopped: "default",
};
const channels = ["稳定版", "Beta 体验版", "Dev 开发版"];
const bytes = (value: number) => value < 1024 ? `${value} B` : value < 1024 ** 2 ? `${(value / 1024).toFixed(1)} KiB` : `${(value / 1024 ** 2).toFixed(1)} MiB`;
export default function Update() {
  const state = useHost();
  const u = state.update;
  const [confirm, setConfirm] = useState<"install" | "exit" | null>(null);
  const busy = !!u && ["checking", "downloading", "verifying", "cancelling", "installing"].includes(u.phase);
  const handedOff = u?.phase === "handed-off";
  const ready = u?.phase === "ready" || (u?.phase === "failed" && u.failedAction === "install");
  const download = !!u?.hasOffer && ["available", "cancelled", "failed"].includes(u.phase) && !ready;
  const tone = phaseTone[u?.phase ?? ""] || "default";
  function command(action: string, data: Record<string, unknown> = {}) {
    if (u) send(`update.${action}`, { revision: u.revision, ...data });
  }
  useEffect(() => { setConfirm(null); }, [state.updatePresentation]);
  useEffect(() => { if (confirm === "install" && !ready) setConfirm(null); }, [ready, confirm]);
  useEffect(() => {
    const hide = (e: KeyboardEvent) => {
      if (e.key === "Escape" && !confirm && !e.defaultPrevented) { e.preventDefault(); send("update.hide"); }
    };
    window.addEventListener("keydown", hide);
    return () => window.removeEventListener("keydown", hide);
  }, [confirm]);
  return <div className="update-window">
    <WindowDock title="客户端更新" closeLabel="隐藏更新窗口" />
    <main className="update-content">
      <header className="update-hero">
        <div><p className="update-eyebrow">锦囊妙计 · {state.version || "正在连接"}</p><h1>客户端更新</h1>
          <p>查看可信更新、校验下载，并在方便时安装。</p></div>
        <Chip size="md" variant="soft" color={tone}>{phases[u?.phase ?? ""] || "正在连接"}</Chip>
      </header>
      <Card className="update-card update-channel-card">
        <Card.Header><Card.Title>更新渠道</Card.Title></Card.Header>
        <Card.Content>
          <ChoiceSelect label="更新渠道" value={String(u?.channel ?? 0)} disabled={!u || busy || handedOff} options={channels}
            onChange={key => command("channel", { channel: Number(key) })} />
          <p className="update-help">切换渠道后需重新检查。不会自动降级。</p>
        </Card.Content>
      </Card>
      <Card className="update-card update-status-card" data-status={u?.phase || "idle"}>
        <Card.Header><div><Card.Title>{u?.version ? "发现版本 " + u.version : "更新状态"}</Card.Title>
          <Card.Description>当前版本 {state.version || "读取中"}</Card.Description></div></Card.Header>
        <Card.Content>
          <Alert status={tone} className="update-status-alert">
            <Alert.Indicator />
            <Alert.Content>
              <Alert.Title>{phases[u?.phase ?? ""] || "正在连接更新服务"}</Alert.Title>
              <Alert.Description><span role="status" aria-live="polite" aria-atomic="true">{u?.message || "正在连接更新服务…"}</span></Alert.Description>
            </Alert.Content>
          </Alert>
          {u && ["checking", "downloading", "verifying", "cancelling", "ready", "installing"].includes(u.phase) &&
            <ProgressBar className="update-progress" value={u.progress} isIndeterminate={u.indeterminate || ["checking", "verifying", "cancelling", "installing"].includes(u.phase)} aria-label="更新进度">
              <Label>{phases[u.phase]}</Label>{!u.indeterminate && ["downloading", "ready"].includes(u.phase) && <ProgressBar.Output />}
              <ProgressBar.Track><ProgressBar.Fill /></ProgressBar.Track>
            </ProgressBar>}
          {u?.bytes != null && u.bytes > 0 && <p className="update-help">已下载 {bytes(u.bytes)}{u.totalBytes ? ` / ${bytes(u.totalBytes)}` : " · 总大小未知"}{u.phase === "downloading" && u.bytesPerSecond ? ` · 平均 ${bytes(u.bytesPerSecond)}/s` : ""}</p>}
          {u?.notes && <details className="update-notes"><summary>查看版本说明</summary><p>{u.notes}</p></details>}
          <Alert status="default" className="update-trust-note"><Alert.Indicator /><Alert.Content><Alert.Description>仅接受官方更新源；下载后验证 SHA-256、可信签名和发布者。校验失败不会安装。</Alert.Description></Alert.Content></Alert>
        </Card.Content>
        <Card.Footer className="update-actions">
          <Button variant="secondary" isDisabled={!u || busy || handedOff} onPress={() => command("check")}>{u?.phase === "failed" && u.failedAction === "check" ? "重试检查" : "检查更新"}</Button>
          {download && <Button isDisabled={busy} onPress={() => command("download")}>{u?.phase === "failed" || u?.phase === "cancelled" ? "重新下载并校验" : "下载并校验"}</Button>}
          {u && ["downloading", "verifying", "cancelling"].includes(u.phase) && <Button variant="danger-soft" isDisabled={u.phase === "cancelling"} onPress={() => command("cancel")}>取消下载</Button>}
          {ready && <Button isDisabled={busy} onPress={() => setConfirm("install")}>{u?.phase === "failed" ? "重试安装" : "安装更新…"}</Button>}
        </Card.Footer>
      </Card>
      <footer className="update-actions update-window-actions">
        <p className="update-help">隐藏窗口可让任务继续；取消下载会清理本次文件。退出应用会停止后台任务。</p>
        <div><Button variant="secondary" onPress={() => send("update.hide")}>隐藏窗口</Button>
          <Button variant="ghost" isDisabled={!u || u.phase === "installing" || handedOff} onPress={() => setConfirm("exit")}>退出应用…</Button></div>
      </footer>
    </main>
    {confirm && <Modal isOpen onOpenChange={open => { if (!open) setConfirm(null); }}>
      <Modal.Backdrop><Modal.Container size="md"><Modal.Dialog>
        <Modal.CloseTrigger aria-label="取消并返回更新窗口" /><Modal.Header><Modal.Heading>{confirm === "install" ? "安装更新并关闭应用？" : "退出锦囊妙计？"}</Modal.Heading></Modal.Header>
        <Modal.Body><p>{confirm === "install" ? "将重新验证更新包，关闭所有主窗口并启动安装器或覆盖更新。请先保存游戏中的操作；安装器仍可能请求权限。" : "将关闭所有主窗口，停止本次检查或下载。下次打开需重新检查或下载；仅隐藏窗口可让任务继续。"}</p></Modal.Body>
        <Modal.Footer><Button autoFocus variant="secondary" onPress={() => setConfirm(null)}>继续留在应用</Button>
          <Button variant={confirm === "exit" ? "danger" : "primary"} onPress={() => { const action = confirm; setConfirm(null); command(action); }}>{confirm === "install" ? "确认安装并关闭应用" : "确认退出应用"}</Button></Modal.Footer>
      </Modal.Dialog></Modal.Container></Modal.Backdrop>
    </Modal>}
  </div>;
}
