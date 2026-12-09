import { useEffect, useRef } from "react";
import { Alert, Button, Card, Chip, ProgressBar } from "@heroui/react";
import { Check, Xmark } from "@gravity-ui/icons";
import { send, useHost, useSurfaceReady } from "./bridge";

const defaultModules = ["客户端", "主窗口", "菜单与登录", "设置", "运行终端", "更新窗口"];
export default function Splash() {
  useSurfaceReady();
  const state = useHost();
  const boot = state.splash ?? { stage: "正在连接本地启动服务", completed: 0, total: 6, phase: "loading" };
  const modules = boot.modules?.length ? boot.modules : defaultModules;
  const retry = useRef<HTMLButtonElement>(null);
  const failed = boot.phase === "failed" || boot.phase === "timeout";
  useEffect(() => { if (failed) retry.current?.focus(); }, [failed]);
  return <main className="startup-splash" aria-label="锦囊妙计启动">
    <header className="startup-heading">
      <img src="/brand.png" alt="" width="52" height="52" onError={(event) => { event.currentTarget.style.display = "none"; }} />
      <div><p className="eyebrow">锦囊妙计</p><h1>让下一次操作，即刻就绪</h1></div>
      <Button isIconOnly variant="ghost" aria-label="取消启动并退出" onPress={() => send("startup.cancel")}><Xmark /></Button>
    </header>
    <Card className="startup-card">
      <Card.Header>
        <div className="startup-status"><Chip color={failed ? "danger" : boot.phase === "ready" ? "success" : "accent"} variant="soft">{failed ? boot.phase === "timeout" ? "准备超时" : "准备中断" : boot.phase === "ready" ? "准备就绪" : "本地预加载"}</Chip><span>{boot.completed} / {boot.total}</span></div>
        <Card.Title aria-live="polite">{boot.stage}</Card.Title>
        <Card.Description>一次准备主窗口、设置与终端；不等待网络登录。</Card.Description>
      </Card.Header>
      <Card.Content>
        <ProgressBar aria-label="本地界面预加载进度" minValue={0} maxValue={Math.max(1,boot.total)} value={boot.completed} color={failed ? "danger" : "accent"}>
          <ProgressBar.Track><ProgressBar.Fill /></ProgressBar.Track>
        </ProgressBar>
        <ol className="startup-modules" aria-label="预加载模块">{modules.map((label,index) => <li key={label} data-state={index < boot.completed ? "ready" : index === boot.completed && !failed ? "current" : "pending"}><span aria-hidden="true">{index < boot.completed ? <Check /> : index+1}</span>{label}</li>)}</ol>
        {failed && <Alert status="danger"><Alert.Content><Alert.Title>{boot.phase === "timeout" ? "初始化超时" : "初始化未完成"}</Alert.Title><Alert.Description>{boot.error || "可以用兼容模式重试，账号与设置不会被删除。"}</Alert.Description></Alert.Content></Alert>}
      </Card.Content>
      {failed && <Card.Footer><Button ref={retry} isDisabled={boot.retrying} onPress={() => send("startup.retry")}>{boot.retrying ? "正在重新启动…" : "以兼容模式重试"}</Button><Button variant="secondary" onPress={() => send("startup.cancel")}>退出</Button></Card.Footer>}
    </Card>
    <p className="startup-footnote">所有准备仅在本机完成。隐藏的界面暂停绘制，按需恢复。</p>
  </main>;
}
