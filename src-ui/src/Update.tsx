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
  const [confirm, setConfirm] = useState<"install" | null>(null);
  const closeRequested = Boolean(state.updateCloseRequested);
  const busy = !!u && ["checking", "downloading", "verifying", "cancelling", "installing"].includes(u.phase);
  const handedOff = u?.phase === "handed-off";
  const ready = u?.phase === "ready" || (u?.phase === "failed" && u.failedAction === "install");
  const download = !!u?.hasOffer && ["available", "cancelled", "failed"].includes(u.phase) && !ready;
  const tone = phaseTone[u?.phase ?? ""] || "default";
  function command(action: string, data: Record<string, unknown> = {}) {
    if (u) send(`update.${action}`, { revision: u.revision, ...data });
  }
  useEffect(() => { setConfirm(null); }, [state.updatePresentation]);
  useEffect(() => { if (closeRequested) setConfirm(null); }, [closeRequested]);
  useEffect(() => { if (confirm === "install" && !ready) setConfirm(null); }, [ready, confirm]);
  useEffect(() => {
    const hide = (e: KeyboardEvent) => {
      if (e.key === "Escape" && !confirm && !closeRequested && !e.defaultPrevented) { e.preventDefault(); send("update.close"); }
    };
    window.addEventListener("keydown", hide);
    return () => window.removeEventListener("keydown", hide);
  }, [confirm, closeRequested]);
  return <div className="update-window">
    <WindowDock title="客户端更新" closeLabel="关闭更新窗口" />
    <main className="update-content">
      <header className="update-hero">
        <div><p className="update-eyebrow">锦囊妙计</p><h1>{u?.version ? "更新至 " + u.version : "客户端更新"}</h1>
          <p>当前版本 {state.version || "读取中"}</p></div>
        <Chip size="md" variant="soft" color={tone}>{phases[u?.phase ?? ""] || "正在连接"}</Chip>
      </header>
      <div className="update-channel">
          <ChoiceSelect label="更新渠道" value={String(u?.channel ?? 0)} disabled={!u || busy || handedOff} options={channels}
            onChange={key => command("channel", { channel: Number(key) })} />
      </div>
      <Card className="update-card update-status-card" data-status={u?.phase || "idle"}>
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
        </Card.Content>
      </Card>
      {u?.notes && <section className="update-release-notes"><h2>本次更新</h2>
        <p>{u.notes.trim().split("\n").filter(line => line.trim() && !line.startsWith("#")).slice(0, 3).join("\n")}</p>
        <details><summary>完整版本说明</summary><p>{u.notes}</p></details>
      </section>}
      <footer className="update-primary-actions">
        <p className="update-help">{ready ? "安装前会重新校验更新包，并关闭游戏窗口。" : "下载完成并通过校验后，可以选择安装。"}</p>
        <div className="update-actions">
          {!download && !ready && <Button isDisabled={!u || busy || handedOff} onPress={() => command("check")}>{busy ? phases[u?.phase ?? ""] : u?.phase === "failed" && u.failedAction === "check" ? "重试检查" : "检查更新"}</Button>}
          {download && <Button isDisabled={busy} onPress={() => command("download")}>{u?.phase === "failed" || u?.phase === "cancelled" ? "重新下载并校验" : "下载并校验"}</Button>}
          {u && ["downloading", "verifying", "cancelling"].includes(u.phase) && <Button variant="danger-soft" isDisabled={u.phase === "cancelling"} onPress={() => command("cancel")}>取消下载</Button>}
          {ready && <Button isDisabled={busy} onPress={() => setConfirm("install")}>{u?.phase === "failed" ? "重试安装" : "安装更新…"}</Button>}
          {ready && u?.phase === "failed" && <Button variant="secondary" onPress={() => command("check")}>检查更新</Button>}
        </div>
      </footer>
    </main>
    {(confirm || closeRequested) && <Modal isOpen onOpenChange={open => { if (!open) { setConfirm(null); if (closeRequested) send("update.continue"); } }}>
      <Modal.Backdrop><Modal.Container size="md"><Modal.Dialog>
        <Modal.CloseTrigger aria-label="返回更新窗口" /><Modal.Header><Modal.Heading>{closeRequested ? "取消下载并关闭更新窗口？" : "安装更新并关闭应用？"}</Modal.Heading></Modal.Header>
        <Modal.Body><p>{closeRequested ? "继续下载会保留此窗口。取消后清理本次临时文件，游戏窗口继续运行。" : "将重新校验更新包，关闭所有游戏窗口并启动安装。请先结束牌局并保存操作。"}</p></Modal.Body>
        <Modal.Footer><Button autoFocus variant={closeRequested ? "primary" : "secondary"} onPress={() => { setConfirm(null); if (closeRequested) send("update.continue"); }}>{closeRequested ? "继续下载" : "暂不安装"}</Button>
          <Button variant={closeRequested ? "danger-soft" : "primary"} isDisabled={u?.phase === "cancelling"} onPress={() => { setConfirm(null); command(closeRequested ? "cancel-close" : "install"); }}>{closeRequested ? "取消下载并关闭" : "确认安装并关闭应用"}</Button></Modal.Footer>
      </Modal.Dialog></Modal.Container></Modal.Backdrop>
    </Modal>}
  </div>;
}
