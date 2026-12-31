import { useEffect, useRef, type CSSProperties } from "react";
import { Alert, Button, Card, Chip, ProgressBar } from "@heroui/react";
import { Xmark } from "@gravity-ui/icons";
import { send, useHost, useSurfaceReady } from "./bridge";
import { startupErrorMessage, startupModuleName, startupPhaseLabel, startupSummary } from "./startup";
export default function Splash() {
  useSurfaceReady();
  const state = useHost();
  const boot = state.startup;
  const { modules, failed, completed, progress, activeModule } = startupSummary(boot);
  const failedModule = modules.find(module => module.phase === "failed");
  const componentUpdates = state.componentUpdates ?? [];
  const stage = failed
    ? (failedModule?.label ?? startupModuleName(failedModule?.moduleId ?? "本地启动模块"))
    : activeModule
      ? (activeModule.label ?? startupModuleName(activeModule.moduleId)) + " · " + startupPhaseLabel(activeModule.phase)
      : modules.length > 0
        ? "桌面已就绪"
        : "正在连接本地启动服务";
  const headline = failed ? "启动需要处理" : completed === modules.length && modules.length > 0 ? "桌面已就绪" : "让每一次开局，\n都准备妥当。";
  const retry = useRef<HTMLButtonElement>(null);
  useEffect(() => { if (failed) retry.current?.focus(); }, [failed]);
  return <main className="startup-splash" aria-label="锦囊妙计启动" data-phase={failed ? "failed" : "loading"}>
    <header className="startup-heading">
      <img src="/brand.png" alt="" width="48" height="48" onError={(event) => { event.currentTarget.style.display = "none"; }} />
      <div><p className="startup-brand-name">锦囊妙计</p><p className="startup-brand-caption">桌面客户端</p></div>
      <Button isIconOnly variant="ghost" aria-label="取消启动并退出" onPress={() => send("startup.cancel")}><Xmark /></Button>
    </header>
    <section className="startup-hero" aria-labelledby="startup-headline">
      <div className="startup-copy">
        <p className="startup-kicker"><span aria-hidden="true" />{failed ? "启动诊断" : "为下一局做好准备"}</p>
        <h1 id="startup-headline" aria-live="polite">{headline}</h1>
        <p>{failed ? "本机准备遇到问题，可以安全重试。" : "账号与本机设置保持安全，正在整理游戏环境。"}</p>
      </div>
      <div className="startup-orbit" style={{ "--startup-progress": `${progress}%` } as CSSProperties} aria-hidden="true">
        <div><strong>{progress}<span>%</span></strong><small>准备进度</small></div>
      </div>
    </section>
    <Card className="startup-card">
      <Card.Header>
        <div className="startup-status"><Chip color={failed ? "danger" : completed === modules.length && modules.length > 0 ? "success" : "accent"} variant="soft">{failed ? "需要恢复" : boot?.retrying ? "正在重试" : "本地启动"}</Chip><span>{completed} / {modules.length} 项已就绪</span></div>
        <Card.Title aria-live="polite">{stage}</Card.Title>
      </Card.Header>
      <Card.Content>
        <ProgressBar aria-label="本地启动进度" minValue={0} maxValue={100} value={progress} color={failed ? "danger" : "accent"}>
          <ProgressBar.Track><ProgressBar.Fill /></ProgressBar.Track>
        </ProgressBar>
        <div className="startup-components" aria-label="内置组件更新状态">
          {componentUpdates.map(item => {
            const name = item.component === "jinnangdai" ? "锦囊袋" : "小抄";
            const isError = item.phase === "error";
            const hasUpdate = ["available", "downloading"].includes(item.phase);
            const label = isError ? "检查失败" : item.phase === "idle" ? "等待检查" : item.phase === "checking" ? "检查中"
              : item.phase === "downloading" ? "下载中"
              : item.phase === "staged" ? "待启动应用"
              : hasUpdate ? "发现 " + item.latestVersion : "已是最新";
            return <div className="startup-component" key={item.component} data-state={isError ? "error" : hasUpdate ? "update" : item.phase} title={item.error ?? undefined}>
              <span>{name} <small>{item.availableVersion}</small></span><span>{label}</span>
            </div>;
          })}
        </div>
        {failed && <Alert status="danger"><Alert.Content><Alert.Title>{failedModule?.label ?? "启动界面"}未完成</Alert.Title><Alert.Description>{startupErrorMessage(boot?.errorCode ?? failedModule?.errorCode)}</Alert.Description></Alert.Content></Alert>}
      </Card.Content>
      {failed && <Card.Footer><Button ref={retry} isDisabled={boot?.retrying} onPress={() => send("startup.retry", { generation: boot?.generation })}>{boot?.retrying ? "正在重新启动…" : "以兼容模式重试"}</Button><Button variant="secondary" onPress={() => send("startup.diagnostics")}>导出诊断</Button><Button variant="secondary" onPress={() => send("startup.cancel")}>退出</Button></Card.Footer>}
    </Card>
    <footer className="startup-footnote"><span>本机环境</span><span aria-hidden="true" /><span>账号数据安全保留</span></footer>
  </main>;
}
