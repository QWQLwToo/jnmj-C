using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jinnangdai.Common.Diagnostics;

internal static class RuntimeLogPresentation
{
    internal static readonly string[] Groups = ["全部分类", "页面与网络", "登录与通信", "背景与媒体", "组件与插件", "保存与权限", "性能与窗口", "其他输出"];
    internal static string Group(string category)
    {
        if (category.Contains("background") || category.Contains("media")) return Groups[3];
        if (category.Contains("login") || category.Contains("qr") || category.Contains("authorization") || category.Contains("gm-")) return Groups[2];
        if (category.Contains("plugin") || category.Contains("component") || category.Contains("injection")) return Groups[4];
        if (category.Contains("settings") || category.Contains("permission") || category.Contains("配置") || category.Contains("设置") || category.Contains("操作")) return Groups[5];
        if (category.Contains("performance") || category.Contains("window") || category.Contains("ui-") || category.Contains("memory")) return Groups[6];
        if (category.Contains("navigation") || category.Contains("webview") || category.Contains("network")) return Groups[1];
        return Groups[7];
    }

    internal static string Message(RuntimeOutput item, bool technical)
    {
        if (technical) return item.Message;
        string raw = item.Message;
        string Field(string key) => Regex.Match(raw, @"(?:^|[; ·])" + Regex.Escape(key) + @"=([^;]+)", RegexOptions.CultureInvariant).Groups[1].Value.Trim();
        string Duration(string key) => double.TryParse(Field(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) ? $"{ms / 1000:0.0} 秒" : "未知";
        switch (item.Category)
        {
            case "performance":
                try
                {
                    using var document = JsonDocument.Parse(raw);
                    if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("WorkingSet", out _) || !document.RootElement.TryGetProperty("ProcessCount", out _))
                        return "资源采样数据不完整，可在技术详情中查看原始记录。";
                    var sample = JsonSerializer.Deserialize<PerformanceSample>(raw);
                    if (sample != null)
                    {
                        string[] groups = sample.MemoryByProcessKind?.Where(item => item.Value.ProcessCount > 0)
                            .OrderByDescending(item => item.Value.PrivateBytes).Take(4)
                            .Select(item => $"{item.Key} {item.Value.WorkingSet / 1048576.0:0.0}/{item.Value.PrivateBytes / 1048576.0:0.0} MiB").ToArray() ?? [];
                        string detail = groups.Length == 0 ? "" : "；进程类型（工作集/私有）：" + string.Join("，", groups);
                        return $"资源采样：{sample.TabCount} 个卡槽，{sample.ProcessCount} 个进程；工作集 {sample.WorkingSet / 1048576.0:0.0} MiB，私有内存 {sample.PrivateBytes / 1048576.0:0.0} MiB；句柄 {sample.HandleCount}，线程 {sample.ThreadCount}；自动恢复 {sample.Recoveries} 次，进程异常 {sample.ProcessFailures} 次{detail}。";
                    }
                }
                catch (JsonException) { }
                return "资源采样未完成，可在技术详情中查看原因。";
            case "navigation-completed":
                return Field("success").Equals("True", StringComparison.OrdinalIgnoreCase)
                    ? $"页面加载完成，用时 {Duration("elapsedMs")}；游戏场景可能仍在加载。"
                    : $"页面加载失败（{Field("error")}），用时 {Duration("elapsedMs")}；请检查网络后重试。";
            case "window-state": return $"窗口布局已重新计算：{Field("width")} × {Field("height")}，缩放 {Field("dpi")}。";
            case "ui-latency": return $"本轮界面最大响应延迟：{Duration("maximumDelayMs")}。";
            case "ui-stall": return $"界面响应延迟 {Duration("delayMs")}；请稍候，持续卡顿时可导出日志反馈。";
            case "settings-save":
                return raw.StartsWith("配置已保存") ? "配置已保存" + (raw.Contains("重试成功") ? "，重试成功。" : "，修改已写入本机。") :
                    raw.StartsWith("正在写入") ? "正在将修改写入本机配置。" : "配置保存失败，修改仍待保存；请检查目录写入权限后点击重试保存。";
            case "login-bridge":
                return $"渠道通信返回状态 {Field("status")}。" + (item.Level is DiagnosticLevel.Error or DiagnosticLevel.Warning ? "如登录没有继续，请检查网络后重试；这一步不代表账号已登录。" : "正在继续授权流程。此状态不代表账号已登录。");
            case "background-state":
                return $"{(raw.StartsWith("大厅") ? "大厅" : "牌局")}背景：{BackgroundState(Field("state"))}。" +
                    (Field("detail").Length > 0 ? Field("detail") + "。" : "") +
                    (item.Level is DiagnosticLevel.Warning or DiagnosticLevel.Error ? "请检查素材格式或重新应用背景，技术详情中可查看原因。" : "");
            case "plugin-runtime":
            case "component-update":
                string[] parts = raw.Split(" · ");
                int phaseIndex = item.Category == "plugin-runtime" ? 2 : 1;
                if (parts.Length <= phaseIndex) return raw;
                string phase = parts[phaseIndex] switch { "running" => "运行中", "ready" => "已就绪", "loaded" => "已装载", "disabled" => "已停用",
                    "error" => "发生错误", "checking" => "正在检查更新", "downloading" => "正在下载", "staged" => "新版已准备，下次载入生效",
                    "latest" => "已是当前更新渠道的最新版本", "cancelled" => "更新已取消", _ => parts[1] };
                string name = parts[0] switch { "jinnangdai" => "锦囊袋", "daxiaochao" => "小抄", _ => parts[0] };
                return $"组件 {name}：{phase}" + (phaseIndex == 2 ? " · " + parts[1] : "") +
                    (parts.Length > phaseIndex + 1 ? " · " + string.Join(" · ", parts.Skip(phaseIndex + 1)) : "");
            case "component-injection": return item.Level is DiagnosticLevel.Error or DiagnosticLevel.Warning ? "游戏增强组件未完成装载；可查看脚本与插件状态并尝试刷新页面。" : "游戏增强组件已完成本次装载。";
            case "webview-ready": return "浏览器内核已就绪，正在准备游戏页面。";
            case "webview-failure": return "浏览器进程出现异常，客户端正在按恢复策略处理；持续出现时请导出日志。";
            case "memory-policy": return raw.Contains("后台内存") || raw.Contains("前台") ? raw : "浏览器资源策略未完成切换，可查看技术详情。";
            default: return raw;
        }
    }

    private static string BackgroundState(string state) => state switch
    {
        "playing" => "动态背景正在播放", "applied" or "ready" or "visible" => "自定义背景已显示",
        "waiting" or "waiting-scene" => "等待进入对应场景", "disabled" => "自定义背景已关闭",
        "fallback" or "poster" => "当前使用静态封面", "error" or "failed" or "unavailable" => "背景暂时不可用",
        "loading" => "正在加载素材", "hidden" => "当前页面暂不显示背景", _ => state.Length == 0 ? "状态未提供" : state
    };
}
