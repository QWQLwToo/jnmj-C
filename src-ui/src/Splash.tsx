import { useEffect, useRef } from "react";
import { Alert, Button, Card, Chip, ProgressBar } from "@heroui/react";
import { Check, Xmark } from "@gravity-ui/icons";
import { send, useHost, useSurfaceReady } from "./bridge";
import { startupErrorMessage, startupModuleName, startupPhaseLabel, startupSummary } from "./startup";
import { LoadingIndicator } from "./LoadingIndicator";
export default function Splash() {
  useSurfaceReady();
  const state = useHost();
  const boot = state.startup;
  const { modules, failed, completed, progress, activeModule } = startupSummary(boot);
  const failedModule = modules.find(module => module.phase === "failed");
  const stage = failed
    ? (failedModule?.label ?? startupModuleName(failedModule?.moduleId ?? "本地启动模块")) + " · 初始化失败"
    : activeModule
      ? (activeModule.label ?? startupModuleName(activeModule.moduleId)) + " · " + startupPhaseLabel(activeModule.phase)
      : modules.length > 0
        ? "启动模块已完成报告"
        : "正在连接本地启动服务";
  const retry = useRef<HTMLButtonElement>(null);
  useEffect(() => { if (failed) retry.current?.focus(); }, [failed]);
  return <main className="startup-splash" aria-label="锦囊妙计启动">
    <header className="startup-heading">
      <img src="/brand.png" alt="" width="52" height="52" onError={(event) => { event.currentTarget.style.display = "none"; }} />
      <div><p className="eyebrow">锦囊妙计</p><h1>让下一次操作，即刻就绪</h1></div>
      <Button isIconOnly variant="ghost" aria-label="取消启动并退出" onPress={() => send("startup.cancel")}><Xmark /></Button>
    </header>
    <Card className="startup-card">
      <Card.Header>
        <div className="startup-status"><Chip color={failed ? "danger" : completed === modules.length && modules.length > 0 ? "success" : "accent"} variant="soft">{failed ? "需要恢复" : boot?.retrying ? "正在重试" : "本地启动"}</Chip><LoadingIndicator size="md" label="启动模块正在初始化" active={!failed && (modules.length === 0 || completed < modules.length)} /><span>{completed} / {modules.length} 项进度完成</span></div>
        <Card.Title aria-live="polite">{stage}</Card.Title>
        <Card.Description>状态来自启动模块实时报告。渠道认证与远程登录在界面可用后进行。</Card.Description>
      </Card.Header>
      <Card.Content>
        <ProgressBar aria-label="本地启动模块进度" minValue={0} maxValue={100} value={progress} color={failed ? "danger" : "accent"}>
          <ProgressBar.Track><ProgressBar.Fill /></ProgressBar.Track>
        </ProgressBar>
        <ol className="startup-modules" aria-label="启动模块状态">{modules.map((module,index) => {
          const ready = module.phase === "surfaceReady" || module.phase === "interactive";
          return <li key={module.moduleId + ":" + module.generation} data-state={ready ? "ready" : module === activeModule || module === failedModule ? "current" : "pending"}>
            <span aria-hidden="true">{ready ? <Check /> : index + 1}</span>
            <span className="startup-module-name">{module.label ?? startupModuleName(module.moduleId)}</span>
            <span className="startup-module-phase" title={module.readyWhen ? `本次目标：${startupPhaseLabel(module.readyWhen)}` : undefined}>{startupPhaseLabel(module.phase)}</span>
          </li>;
        })}</ol>
        {failed && <Alert status="danger"><Alert.Content><Alert.Title>初始化未完成</Alert.Title><Alert.Description>{startupErrorMessage(boot?.errorCode ?? failedModule?.errorCode)}</Alert.Description></Alert.Content></Alert>}
      </Card.Content>
      {failed && <Card.Footer><Button ref={retry} isDisabled={boot?.retrying} onPress={() => send("startup.retry", { generation: boot?.generation })}>{boot?.retrying ? "正在重新启动…" : "以兼容模式重试"}</Button><Button variant="secondary" onPress={() => send("startup.cancel")}>退出</Button></Card.Footer>}
    </Card>
    <p className="startup-footnote">所有准备仅在本机完成。隐藏的界面暂停绘制，按需恢复。</p>
  </main>;
}
