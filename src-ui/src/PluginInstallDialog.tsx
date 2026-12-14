import { useState } from "react";
import { Alert, Button, Input, Label, Modal, TextField } from "@heroui/react";
import { DropZone } from "@heroui-pro/react/drop-zone";
import { send } from "./bridge";

function installRequest(action: string, data: Record<string, unknown>, timeout = 10000) {
  return new Promise<void>((resolve, reject) => {
    const webview = window.chrome?.webview;
    const operationId = send(action, data);
    const finish = (error?: string) => {
      clearTimeout(timer);
      webview?.removeEventListener("message", onMessage);
      if (error) reject(new Error(error));
      else resolve();
    };
    const onMessage = (event: MessageEvent) => {
      if (event.data?.type === "plugin-install-result" && event.data.operationId === operationId) {
        finish(event.data.error || undefined);
      }
    };
    const timer = window.setTimeout(() => finish("安装请求超时，请重试。"), timeout);
    webview?.addEventListener("message", onMessage);
  });
}

export function PluginInstallDialog({ busy, blocked }: { busy: boolean; blocked: boolean }) {
  const [open, setOpen] = useState(false);
  const [file, setFile] = useState<File | null>(null);
  const [url, setUrl] = useState("");
  const [error, setError] = useState("");
  const [installing, setInstalling] = useState(false);
  const disabled = busy || installing;
  const choose = (selected?: File) => {
    if (!selected || disabled) return;
    if (!/\.js$/i.test(selected.name) || selected.size <= 0 || selected.size > 16 * 1024 * 1024) {
      setFile(null);
      setError("请选择不超过 16 MB 的非空 .js 文件。");
      return;
    }
    setFile(selected);
    setError("");
  };
  const install = async (kind: "file" | "url") => {
    if (disabled) return;
    setError("");
    setInstalling(true);
    const uploadId = crypto.randomUUID();
    try {
      if (kind === "url") {
        const link = URL.parse(url.trim());
        if (!link || link.protocol !== "https:" || link.port || link.username || link.password)
          throw new Error("请输入使用标准端口的 HTTPS 链接。");
        await installRequest("plugin.install-url", { url: link.href }, 300000);
      } else if (file) {
        await installRequest("plugin.upload.begin", { uploadId, filename: file.name, length: file.size });
        const chunkSize = 16 * 1024;
        for (let offset = 0; offset < file.size; offset += chunkSize) {
          const bytes = new Uint8Array(await file.slice(offset, offset + chunkSize).arrayBuffer());
          await installRequest("plugin.upload.append", { uploadId, offset, content: btoa(String.fromCharCode(...bytes)) });
        }
        await installRequest("plugin.install-upload", { uploadId }, 300000);
      }
      setOpen(false);
    } catch (failure) {
      if (kind === "file") send("plugin.upload.cancel", { uploadId });
      setError(failure instanceof Error ? failure.message : "安装失败，请重试。");
    } finally {
      setInstalling(false);
    }
  };
  return <Modal isOpen={open && !blocked} onOpenChange={next => { if (!disabled && !blocked) setOpen(next); }}>
    <Button size="sm" variant="secondary" isDisabled={disabled} onPress={() => {
      setFile(null); setUrl(""); setError(""); setOpen(true);
    }}>新增脚本</Button>
    <Modal.Backdrop isDismissable={!disabled} isKeyboardDismissDisabled={disabled}>
      <Modal.Container size="md">
        <Modal.Dialog className="plugin-install-dialog">
          {!disabled && <Modal.CloseTrigger aria-label="关闭新增脚本" />}
          <Modal.Header><Modal.Heading>新增脚本</Modal.Heading></Modal.Header>
          <Modal.Body>
            <DropZone.Root>
              <DropZone.Area aria-label="拖放 JavaScript 文件" isDisabled={disabled} onDrop={async event => {
                const item = event.items.find(candidate => candidate.kind === "file");
                if (item?.kind !== "file") return;
                try { choose(await item.getFile()); }
                catch { setError("读取脚本失败，请重新选择文件。"); }
              }}>
                <DropZone.Icon />
                <DropZone.Label>{file?.name ?? "将 .js 文件拖到这里"}</DropZone.Label>
                <DropZone.Description>单个文件最大 16 MB</DropZone.Description>
                <DropZone.Input accept=".js,application/javascript,text/javascript" onSelect={files => choose(files.item(0) ?? undefined)} />
                <DropZone.Trigger>选择文件</DropZone.Trigger>
              </DropZone.Area>
            </DropZone.Root>
            <div className="plugin-url-install">
              <TextField value={url} onChange={setUrl} isDisabled={disabled}>
                <Label>HTTPS 脚本链接</Label><Input type="url" placeholder="https://…/plugin.user.js" />
              </TextField>
              <Button variant="secondary" isDisabled={!url.trim() || disabled} onPress={() => void install("url")}>下载并安装</Button>
            </div>
            {error && <Alert status="danger" role="alert"><Alert.Indicator /><Alert.Content><Alert.Title>{error}</Alert.Title></Alert.Content></Alert>}
          </Modal.Body>
          <Modal.Footer>
            <Button variant="tertiary" isDisabled={disabled} onPress={() => setOpen(false)}>取消</Button>
            <Button isDisabled={!file || disabled} onPress={() => void install("file")}>{installing ? "正在安装…" : "安装本地脚本"}</Button>
          </Modal.Footer>
        </Modal.Dialog>
      </Modal.Container>
    </Modal.Backdrop>
  </Modal>;
}
