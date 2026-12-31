export type StartupModule = { moduleId: string; label?: string; readyWhen?: string; generation: number; phase: string; progress: number; errorCode?: string | null };
export type StartupSnapshot = { generation: number; retrying: boolean; errorCode?: string | null; modules: StartupModule[] };
const safeCode = (value: unknown): value is string => typeof value === "string" && /^[a-zA-Z0-9._-]{1,96}$/.test(value);

// No timer advances progress. A late callback from a retired startup generation
// cannot replace the current module registry or make retry target the old run.
export function readStartupSnapshot(value: unknown, currentGeneration = -1): StartupSnapshot | null {
  if (!value || typeof value !== "object") return null;
  const input = value as Record<string, unknown>;
  if (!Number.isSafeInteger(input.generation) || Number(input.generation) < Math.max(0, currentGeneration) ||
      typeof input.retrying !== "boolean" || !Array.isArray(input.modules) || input.modules.length > 64 ||
      (input.errorCode != null && !safeCode(input.errorCode))) return null;
  const ids = new Set<string>();
  const modules: StartupModule[] = [];
  for (const item of input.modules) {
    if (!item || typeof item !== "object" || !safeCode(item.moduleId) || ids.has(item.moduleId) ||
        item.generation !== input.generation || !safeCode(item.phase) || typeof item.progress !== "number" ||
        !Number.isFinite(item.progress) || (item.readyWhen != null && !["resourcesWarm", "surfaceReady", "interactive"].includes(item.readyWhen)) ||
        (item.errorCode != null && !safeCode(item.errorCode))) return null;
    ids.add(item.moduleId);
    modules.push({ moduleId: item.moduleId, generation: item.generation, phase: item.phase,
      progress: Math.max(0, Math.min(1, item.progress)), errorCode: item.errorCode, readyWhen: item.readyWhen,
      ...(typeof item.label === "string" && item.label.length <= 100 ? { label: item.label } : {}) });
  }
  return { generation: Number(input.generation), retrying: input.retrying, errorCode: input.errorCode as string | null | undefined, modules };
}

export function startupSummary(boot?: StartupSnapshot) {
  const modules = boot?.modules ?? [];
  return { modules,
    failed: modules.some(module => module.phase === "failed") || Boolean(boot?.errorCode),
    completed: modules.filter(module => module.progress === 1 && !["failed", "cancelled"].includes(module.phase)).length,
    progress: modules.length ? Math.round(modules.reduce((sum, module) => sum + module.progress, 0) / modules.length * 100) : 0,
    activeModule: modules.find(module => module.progress < 1 && !["failed", "cancelled"].includes(module.phase)),
  };
}

const names: Record<string, string> = {
  "main-handoff": "显示主窗口",
  "create-main-window": "加载主窗口",
  "initialize-core": "初始化客户端",
  "session-cache": "准备本地缓存",
  "component-updates": "启动组件检查",
  "resource-health": "资源检查",
  "config-services": "本地服务",
  "browser-environment": "浏览环境",
  "main-surface": "主窗口",
  "menus-auth-ui": "菜单与登录",
  "settings-surface": "设置窗口",
  terminal: "运行终端",
  "terminal-surface": "运行终端",
  "scripts-plugins-index": "脚本与插件索引",
  "background-index": "背景资源索引",
  "update-service": "更新服务",
  "channel-session": "渠道会话",
};

const errors: Record<string, string> = {
  "startup.timeout.unresponsive": "启动模块未能响应。请导出诊断或以兼容模式重试。",
  "startup.storage.blocked": "本地设置读取失败。已保留原文件，可在诊断中检查存储状态。",
  "startup.window.closed": "主窗口在启动完成前已关闭，请重新打开客户端。",
  "webview-runtime-missing": "系统浏览器运行组件不可用。安装或修复 WebView2 后可以重试。",
  "resource-integrity": "本地资源检查未通过。原有数据已保留，可以重试启动。",
  "startup-timeout": "启动模块响应超时。可以用兼容模式重新初始化。",
  "environment-unavailable": "浏览器环境没有建立。可以重试初始化。",
  "module-failed": "一个本地模块没有完成初始化。可以用兼容模式重试。",
  "startup.module.failed": "一个本地模块没有完成初始化。可以用兼容模式重试。",
  "startup.module.timeout": "启动模块响应超时。可以用兼容模式重新初始化。",
  "startup.retry.failed": "无法重新启动。请退出客户端后重新打开；账号与设置仍保留。",
  "startup.timeout": "启动模块响应超时。可以用兼容模式重新初始化。",
};

export function startupModuleName(moduleId: string) {
  return names[moduleId] ?? moduleId;
}

export function startupPhaseLabel(phase: StartupModule["phase"]) {
  switch (phase) {
    case "registered": return "等待载入";
    case "resourcesWarm": return "资源已预热";
    case "surfaceReady": return "内容就绪";
    case "interactive": return "可交互";
    case "retrying": return "正在重试";
    case "failed": return "初始化失败";
    case "cancelled": return "已取消";
    default: return "正在初始化";
  }
}

export function startupErrorMessage(code?: string | null) {
  if (!code) return "启动服务报告了可恢复错误。原有账号和设置已保留。";
  return errors[code] ?? "启动服务报告可恢复错误。原有账号和设置已保留，可以重试启动。";
}
