import { WindowDock } from "./WindowDock";
import { useEffect, useRef, useState } from "react";
import {
  Alert,
  Button,
  Card,
  Chip,
  Input,
  Sheet,
  SearchField,
  Modal,
  Popover,
  Switch,
  Table,
  TextField,
} from "@heroui/react";
import { DropZone } from "@heroui-pro/react/drop-zone";
import { EmptyState } from "@heroui-pro/react/empty-state";
import { ItemCard } from "@heroui-pro/react/item-card";
import { Segment } from "@heroui-pro/react/segment";
import { Sidebar } from "@heroui-pro/react/sidebar";
import { Gear, Palette, Person, Display, Code, ChartColumn, ShieldCheck, ArrowDownToLine, Flask, FileText } from "@gravity-ui/icons";
import {
  send,
  useHost,
  useReducedMotion,
  type Node,
} from "./bridge";
import { NodeView } from "./NodeView";
import { Notifications } from "./Notifications";
import { ViewportSettings } from "./ViewportSettings";
import { Terminal } from "./Terminal";
const sections = [
  {
    id: "General",
    icon: Gear,
    label: "常规与启动",
    description: "设置启动行为、新标签页的静音状态，以及退出时是否确认。",
  },
  {
    id: "Appearance",
    icon: Palette,
    label: "界面与主题",
    description: "选择浅色、深色或跟随系统。关闭动效后，设置界面的过渡动画会减少。",
  },
  {
    id: "Accounts",
    icon: Person,
    label: "账号与登录",
    description: "管理已保存的游戏账号和授权记录。账号凭据由 Windows 加密后保存在本机。",
  },
  {
    id: "Experimental",
    icon: Display,
    label: "游戏显示",
    description: "智能匹配会随窗口变化适配画面。手动模式可拖动调整框或使用滑块。选择“无”可恢复游戏原始布局。",
  },
  {
    id: "Plugins",
    icon: Code,
    label: "脚本与插件",
    description: "可通过本地 .js 文件或 HTTPS 链接安装脚本。更改会先保存，应用到当前游戏标签时需要重载该页。",
  },
  {
    id: "Performance",
    icon: ChartColumn,
    label: "性能与诊断",
    description: "查看标签页、资源占用和启动诊断。调整硬件加速后按界面提示重启。",
  },
  {
    id: "Permissions",
    icon: ShieldCheck,
    label: "隐私与权限",
    description: "为网页配置摄像头、麦克风、定位、通知和剪贴板权限。",
  },
  {
    id: "Updates",
    icon: ArrowDownToLine,
    label: "更新与关于",
    description: "查看客户端和内置组件版本。已下载的内置脚本更新会在下次进入游戏或重载后生效。",
  },
  {
    id: "Experiments",
    icon: Flask,
    label: "实验性功能",
    description: "为牌局和大厅选择背景。本地自定义牌局背景固定显示在列表第二项。",
  },
];
const nodeText = (node: Node): string =>
  [node.heading, node.text, ...(node.children || []).map(nodeText)].filter(Boolean).join(" ");
function Blank({ title, text }: { title: string; text: string }) {
  return (
    <EmptyState className="empty">
      <EmptyState.Header>
        <EmptyState.Title>{title}</EmptyState.Title>
        <EmptyState.Description>{text}</EmptyState.Description>
      </EmptyState.Header>
    </EmptyState>
  );
}
export default function Settings() {
  const inlineTerminal = useRef<HTMLDivElement>(null);
  const state = useHost(),
    [query, setQuery] = useState(""),
    [accountQuery, setAccountQuery] = useState(""),
    [pluginTab, setPluginTab] = useState("installed"),
    [url, setUrl] = useState(""),
    [addPluginOpen, setAddPluginOpen] = useState(false),
    [pluginFile, setPluginFile] = useState<File | null>(null),
    [pluginError, setPluginError] = useState(""),
    [visibleAccounts, setVisibleAccounts] = useState(24);
  const active = sections.find((s) => s.id === state.section) || sections[0];
  const reduceMotion = useReducedMotion(state.animations);
  const search = useRef<HTMLInputElement>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  const previousSection = useRef(state.section);
  const dialogFocus = useRef<HTMLElement | null>(null);
  const busy = Boolean(state.busyAction);
  const respond = (result: string) => send("dialog", { id: state.dialog?.id, result });
  const selectPluginFile = (file: File | undefined) => {
    setPluginError("");
    if (!file) return;
    if (!file.name.toLocaleLowerCase().endsWith(".js")) {
      setPluginFile(null); setPluginError("请选择 .js 文件。");
    } else if (file.size <= 0 || file.size > 16 * 1024 * 1024) {
      setPluginFile(null); setPluginError("插件文件必须大于 0 且不超过 16 MB。");
    } else setPluginFile(file);
  };
  const installPluginFile = async () => {
    if (!pluginFile) return;
    try {
      const bytes = new Uint8Array(await pluginFile.arrayBuffer());
      let binary = "";
      for (let offset = 0; offset < bytes.length; offset += 0x8000)
        binary += String.fromCharCode(...bytes.subarray(offset, offset + 0x8000));
      send("plugin.install-content", { filename: pluginFile.name, content: btoa(binary) });
      setAddPluginOpen(false); setPluginFile(null);
    } catch (error) {
      setPluginError(error instanceof Error ? error.message : "读取插件文件失败。");
    }
  };
  useEffect(() => {
    if (state.terminal !== "inline") return;
    let second = 0;
    const first = requestAnimationFrame(() => { second = requestAnimationFrame(() => {
      const bounds = inlineTerminal.current?.getBoundingClientRect();
      if (bounds && bounds.width > 0 && bounds.height > 0 && !document.hidden)
        send("terminal.inline-painted", { revision: state.terminalRevision, width: bounds.width, height: bounds.height });
    }); });
    return () => { cancelAnimationFrame(first); cancelAnimationFrame(second); };
  }, [state.terminal, state.terminalRevision]);
  useEffect(() => {
    const remember = (event: FocusEvent) => {
      const target = event.target;
      if (target instanceof HTMLElement && target.closest(".settings-frame") && !target.closest('[role="dialog"]')) dialogFocus.current = target;
    };
    document.addEventListener("focusin", remember);
    return () => document.removeEventListener("focusin", remember);
  }, []);
  useEffect(() => {
    if (previousSection.current !== state.section) {
      previousSection.current = state.section;
      if (document.activeElement === document.body) heading.current?.focus({ preventScroll: true });
    }
  }, [state.section]);
  useEffect(() => {
    if (!state.dialog && dialogFocus.current) {
      const target = dialogFocus.current;
      const frame = requestAnimationFrame(() => (target.isConnected && !target.matches(':disabled,[aria-disabled="true"]') ? target : heading.current)?.focus({ preventScroll: true }));
      return () => cancelAnimationFrame(frame);
    }
  }, [state.dialog?.id]);
  useEffect(() => {
    const key = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "f" && !state.dialog) {
        event.preventDefault(); search.current?.focus(); search.current?.select();
      }
    };
    window.addEventListener("keydown", key);
    return () => window.removeEventListener("keydown", key);
  }, [Boolean(state.dialog)]);
  useEffect(() => setVisibleAccounts(24), [accountQuery]);
  useEffect(() => {
    if (!state.marketEnabled) setPluginTab("installed");
  }, [state.marketEnabled]);
  useEffect(() => {
    document.querySelector(".settings-scroll")?.scrollTo({ top: 0 });
    setVisibleAccounts(24);
  }, [state.section]);
  const normalizedQuery = query.trim().toLocaleLowerCase();
  const cards = state.nodes.filter(
    (n) =>
      n.kind !== "hero-header" &&
      (!normalizedQuery || nodeText(n).toLocaleLowerCase().includes(normalizedQuery)),
  );
  const matching = sections.filter((s) => s.label.toLocaleLowerCase().includes(normalizedQuery));
  const accounts = state.accounts.filter((a) =>
    `${a.nick} ${a.channel}`.toLocaleLowerCase().includes(accountQuery.trim().toLocaleLowerCase()),
  );
  const nav = (s: string) => {
    setQuery("");
    send("navigate", { section: s });
  };
  const menu = (items: typeof sections, label: string) => (
    <Sidebar.Menu aria-label={label}>
      {items.map((s) => (
        <Sidebar.MenuItem
          id={s.id}
          key={s.id}
          textValue={s.label}
          aria-label={s.label}
          tooltip={s.label}
          isCurrent={state.section === s.id}
          onAction={() => nav(s.id)}
        >
          <Sidebar.MenuIcon aria-hidden="true"><s.icon /></Sidebar.MenuIcon>
          <Sidebar.MenuLabel>{s.label}</Sidebar.MenuLabel>
        </Sidebar.MenuItem>
      ))}
    </Sidebar.Menu>
  );
  const mainMenu = menu(sections.filter((s) => s.id !== "Experiments"), "设置分类");
  const experimentsMenu = menu(sections.filter((s) => s.id === "Experiments"), "实验性功能");
  const feedbackStatus = state.persistencePhase === "failed" || /失败|错误/.test(state.status)
    ? "danger" : state.busyAction || /正在保存/.test(state.status)
      ? "accent" : state.persistencePhase === "defaults" ? "warning" : state.persistencePhase === "saved" ? "success" : "default";
  const feedbackTitles = { danger: "保存或操作未完成", accent: "正在处理更改", warning: "正在使用默认设置", success: "设置已保存", default: "设置状态" };
  return (
    <>
      <div className="settings-frame" data-terminal={state.terminal}>
        <div className="settings-workspace">
          <WindowDock title="设置 · 锦囊妙计" />
          <Sidebar.Provider className="settings-layout" defaultOpen reduceMotion={reduceMotion}>
            <Sidebar className="settings-sidebar">
              <Sidebar.Header>
                <div className="settings-sidebar-heading">
                  <span className="settings-sidebar-title">客户端设置</span>
                  <Sidebar.Trigger aria-label="展开或收起客户端设置导航" />
                </div>
              </Sidebar.Header>
              <Sidebar.Content>
                <SearchField className="settings-search" aria-label="搜索设置" value={query} onChange={setQuery}>
                  <SearchField.Group><SearchField.SearchIcon /><SearchField.Input ref={search} placeholder="搜索设置…" /><SearchField.ClearButton aria-label="清除设置搜索" /></SearchField.Group>
                </SearchField>
                <Sidebar.Group>{mainMenu}</Sidebar.Group>
              </Sidebar.Content>
              <Sidebar.Footer className="settings-experiments">{experimentsMenu}</Sidebar.Footer>
            </Sidebar>
            <Sidebar.Mobile>
              <Sidebar.Header>
                <Sheet.Heading className="settings-mobile-title">客户端设置</Sheet.Heading>
              </Sidebar.Header>
              <Sidebar.Content>
                <Sidebar.Group>{mainMenu}</Sidebar.Group>
              </Sidebar.Content>
              <Sidebar.Footer className="settings-experiments">{experimentsMenu}</Sidebar.Footer>
            </Sidebar.Mobile>
            <Sidebar.Main className="settings-main">
              <main className="settings-scroll">
                <div className="settings-content">
                  <header className="page-heading">
                    <h1 ref={heading} tabIndex={-1}>{active.label}</h1>
                    <Popover>
                      <Button variant="outline" size="sm"><FileText aria-hidden="true" />说明</Button>
                      <Popover.Content className="settings-help-popover">
                        <Popover.Dialog>
                          <Popover.Heading>设置说明</Popover.Heading>
                          <p>{active.description}</p>
                        </Popover.Dialog>
                      </Popover.Content>
                    </Popover>
                  </header>
                  {query && matching.length > 0 && (
                    <div className="search-results">
                      {matching.map((s) => (
                        <Button
                          key={s.id}
                          variant="secondary"
                          size="sm"
                          onPress={() => nav(s.id)}
                        >
                          {s.label}
                        </Button>
                      ))}
                    </div>
                  )}
                  {state.section === "Performance" && state.slotSnapshot && <Card className="runtime-slot-summary" aria-label="当前卡槽状态">
                    <Card.Header><Card.Title>{state.slotSnapshot.activeSlotCount} 个卡槽</Card.Title>
                      <Card.Description>全局实时状态；卡槽编号不是累计数量。</Card.Description></Card.Header>
                    <Card.Content><p>当前窗口 {state.slotSnapshot.windowSlotCount} 个 · 加载中 {state.slotSnapshot.loadingCount} 个 · 异常 {state.slotSnapshot.failedCount} 个</p></Card.Content>
                  </Card>}
                  {state.section === "Accounts" && (
                    <section className="account-section">
                      <div className="section-heading">
                        <div>
                          <h2>
                            凭据箱 <span>{accounts.length}</span>
                          </h2>
                          <p>只显示昵称。登录信息由 Windows 加密保存在本机。</p>
                        </div>
                        <SearchField
                          aria-label="搜索账号昵称或渠道"
                          value={accountQuery}
                          onChange={setAccountQuery}
                        >
                          <SearchField.Group><SearchField.SearchIcon /><SearchField.Input placeholder="搜索昵称或渠道" /><SearchField.ClearButton aria-label="清除账号搜索" /></SearchField.Group>
                        </SearchField>
                      </div>
                      {accounts.length === 0 ? (
                        <>
                          <Blank
                            title={accountQuery.trim() ? "没有匹配的账号" : "凭据箱暂时没有账号"}
                            text={accountQuery.trim() ? "换个昵称或渠道再试试。" : "在软件内完成登录后，凭据会自动同步到这里。"}
                          />
                          {accountQuery.trim() && <Button variant="secondary" onPress={() => setAccountQuery("")}>清除搜索</Button>}
                        </>
                      ) : (
                        <div className="account-grid">
                          {accounts.slice(0, visibleAccounts).map((a) => (
                            <Card key={a.id} className="account-card">
                              <Card.Header>
                                <div className="account-avatar">
                                  {a.nick.slice(0, 1)}
                                </div>
                                <div className="account-info">
                                  <Card.Title>{a.nick}</Card.Title>
                                  <Card.Description>
                                    {a.channel}
                                  </Card.Description>
                                </div>
                                <Chip size="sm" variant="soft">
                                  已保存
                                </Chip>
                              </Card.Header>
                              <Card.Content>
                                <p className="account-date">
                                  {a.lastUsedAt
                                    ? `最近使用 ${new Date(a.lastUsedAt).toLocaleDateString("zh-CN")}`
                                    : "等待首次使用"}
                                </p>
                              </Card.Content>
                              <Card.Footer>
                                <Button
                                  size="sm"
                                  isDisabled={busy}
                                  onPress={() =>
                                    send("account.login", { id: a.id })
                                  }
                                >
                                  登录
                                </Button>
                                <Button
                                  size="sm"
                                  variant="ghost"
                                  aria-label={`删除 ${a.nick} 的凭据`}
                                  isDisabled={busy}
                                  onPress={() =>
                                    send("account.remove", { id: a.id })
                                  }
                                >
                                  删除
                                </Button>
                              </Card.Footer>
                            </Card>
                          ))}
                        </div>
                      )}
                      {accounts.length > visibleAccounts && (
                        <Button
                          variant="secondary"
                          onPress={() => setVisibleAccounts((v) => v + 24)}
                        >
                          加载更多账号
                        </Button>
                      )}
                    </section>
                  )}
                  {state.section === "Plugins" && (
                    <>
                      <Segment
                        aria-label="插件页面"
                        selectedKey={pluginTab}
                        onSelectionChange={(key) => {
                          if (key === "installed" || state.marketEnabled)
                            setPluginTab(String(key));
                        }}
                      >
                        <Segment.Item id="installed">已安装</Segment.Item>
                        {state.marketAvailable && (
                          <Segment.Item
                            id="market"
                            isDisabled={!state.marketEnabled}
                          >
                            插件市场
                          </Segment.Item>
                        )}
                      </Segment>
                      {pluginTab === "market" && state.marketAvailable ? (
                        <Card className="market-panel">
                          <Card.Header>
                            <Chip color="accent" variant="soft">
                              Dev 实验室
                            </Chip>
                            <Card.Title>插件市场</Card.Title>
                            <Card.Description>
                              管理壳子扩展与自定义脚本。
                            </Card.Description>
                          </Card.Header>
                          <Card.Content>
                            <Blank
                              title="准备好添加你的第一个插件"
                              text="目前支持本地脚本和 HTTPS 脚本链接。远程目录尚未开放。"
                            />
                            <div className="install-row">
                              <TextField
                                aria-label="插件 HTTPS 链接"
                                value={url}
                                onChange={setUrl}
                              >
                                <Input placeholder="https://…/plugin.user.js" />
                              </TextField>
                              <Button
                                onPress={() =>
                                  send("plugin.install-url", { url })
                                }
                                isDisabled={!url.trim() || busy}
                              >
                                从链接安装
                              </Button>
                              <Button
                                variant="secondary"
                                isDisabled={busy}
                                onPress={() => send("plugin.install")}
                              >
                                选择本地脚本
                              </Button>
                            </div>
                          </Card.Content>
                        </Card>
                      ) : (
                        <>
                          {state.marketAvailable && <ItemCard className="market-plugin">
                            <ItemCard.Content>
                              <ItemCard.Title>插件市场</ItemCard.Title>
                              <ItemCard.Description>
                                {state.marketAvailable
                                  ? "开启后解锁第二个标签页，浏览和管理扩展。"
                                  : "仅 Dev 客户端可用，正式版和 Beta 版暂不开放。"}
                              </ItemCard.Description>
                            </ItemCard.Content>
                            <ItemCard.Action>
                              <Switch
                                aria-label="启用插件市场"
                                isDisabled={!state.marketAvailable}
                                isSelected={state.marketEnabled}
                                onChange={(enabled) =>
                                  send("plugin.toggle", {
                                    id: "shell-marketplace",
                                    enabled,
                                  })
                                }
                              >
                                <Switch.Content>
                                  <Switch.Control>
                                    <Switch.Thumb />
                                  </Switch.Control>
                                </Switch.Content>
                              </Switch>
                            </ItemCard.Action>
                          </ItemCard>}
                          <div className="section-heading">
                            <div>
                              <h2>
                                自定义插件 <span>{state.plugins.length}</span>
                              </h2>
                              <p>
                                安装后无需逐次确认，会在匹配的游戏页直接运行。安全预检会拦截可识别的账号、密码、令牌、Cookie 与会话存储读取；混淆或动态生成代码可能绕过检查。
                              </p>
                            </div>
                            <Modal isOpen={addPluginOpen} onOpenChange={setAddPluginOpen}>
                              <Button
                                size="sm"
                                variant="secondary"
                                isDisabled={busy}
                                onPress={() => { setPluginError(""); setPluginFile(null); setAddPluginOpen(true); }}
                              >
                                添加新插件
                              </Button>
                              <Modal.Backdrop>
                                <Modal.Container size="md">
                                  <Modal.Dialog>
                                    <Modal.CloseTrigger />
                                    <Modal.Header><Modal.Heading>添加新插件</Modal.Heading></Modal.Header>
                                    <Modal.Body>
                                      <p className="plugin-install-description">拖放本地 .js 文件，或选择文件；也可以粘贴标准端口 HTTPS 脚本链接。</p>
                                      <DropZone.Root className="plugin-drop-zone">
                                        <DropZone.Area aria-label="拖放 JavaScript 插件文件" onDrop={async event => {
                                          const item = event.items.find(candidate => candidate.kind === "file");
                                          if (item?.kind === "file") selectPluginFile(await item.getFile());
                                        }}>
                                          <DropZone.Icon />
                                          <DropZone.Label>{pluginFile?.name ?? "将 .js 文件拖放到这里"}</DropZone.Label>
                                          <DropZone.Description>文件不会离开本机；安装前会进行脚本校验。</DropZone.Description>
                                          <DropZone.Input accept=".js,application/javascript,text/javascript" onSelect={files => selectPluginFile(files.item(0) ?? undefined)} />
                                          <DropZone.Trigger>选择本地文件</DropZone.Trigger>
                                        </DropZone.Area>
                                      </DropZone.Root>
                                      <div className="plugin-url-install">
                                        <TextField aria-label="插件 HTTPS 链接" value={url} onChange={setUrl}>
                                          <Input type="url" placeholder="https://…/plugin.user.js" />
                                        </TextField>
                                        <Button variant="secondary" isDisabled={!url.trim() || busy} onPress={() => {
                                          send("plugin.install-url", { url });
                                          setAddPluginOpen(false);
                                        }}>从链接下载并安装</Button>
                                      </div>
                                      {pluginError && <Alert status="danger"><Alert.Indicator /><Alert.Content><Alert.Title>无法读取该文件</Alert.Title><Alert.Description>{pluginError}</Alert.Description></Alert.Content></Alert>}
                                    </Modal.Body>
                                    <Modal.Footer>
                                      <Button variant="tertiary" onPress={() => setAddPluginOpen(false)}>取消</Button>
                                      <Button isDisabled={!pluginFile || busy} onPress={() => void installPluginFile()}>安装本地插件</Button>
                                    </Modal.Footer>
                                  </Modal.Dialog>
                                </Modal.Container>
                              </Modal.Backdrop>
                            </Modal>
                          </div>
                          <div className="plugin-grid">
                            {state.plugins.map((p) => (
                              <Card className="plugin-card" key={p.id}>
                                <Card.Header>
                                  <div>
                                    <Card.Title>{p.name}</Card.Title>
                                    <Card.Description>
                                      {p.version}
                                    </Card.Description>
                                  </div>
                                  <Switch
                                    aria-label={`启用 ${p.name}`}
                                    isSelected={p.enabled}
                                    onChange={(enabled) =>
                                      send("plugin.toggle", {
                                        id: p.id,
                                        enabled,
                                      })
                                    }
                                  >
                                    <Switch.Content>
                                      <Switch.Control>
                                        <Switch.Thumb />
                                      </Switch.Control>
                                    </Switch.Content>
                                  </Switch>
                                </Card.Header>
                                <Card.Content>
                                  <p className="plugin-status">{p.status}</p>
                                    {p.note?.startsWith("安全检查已自动停用：") && (
                                      <p className="plugin-status">{p.note}</p>
                                    )}
                                </Card.Content>
                                <Card.Footer>
                                  <Chip
                                    size="sm"
                                    color={p.enabled ? "success" : "default"}
                                    variant="soft"
                                  >
                                    {p.enabled ? "已启用" : "已停用"}
                                  </Chip>
                                  <Button
                                    size="sm"
                                    variant="ghost"
                                    isDisabled={busy}
                                    onPress={() =>
                                      send("plugin.manage", { id: p.id })
                                    }
                                  >
                                    管理
                                  </Button>
                                </Card.Footer>
                              </Card>
                            ))}
                          </div>
                          {state.plugins.length === 0 && (
                            <Blank
                              title="还没有自定义插件"
                              text="点击“添加新插件”，选择本地 .js 文件或输入 HTTPS 链接。"
                            />
                          )}
                        </>
                      )}
                    </>
                  )}
                  {(state.section !== "Plugins" ||
                    pluginTab === "installed") && (
                    <>
                    {state.section === "Updates" && <section className="version-table" aria-label="版本与关于">
                      <div className="section-heading"><div><h2>版本与组件</h2><p>客户端与运行环境信息。</p></div></div>
                      <Table>
                        <Table.ScrollContainer>
                          <Table.Content aria-label="客户端版本信息">
                            <Table.Header><Table.Column isRowHeader>项目</Table.Column><Table.Column>版本</Table.Column><Table.Column>说明</Table.Column></Table.Header>
                            <Table.Body>
                              <Table.Row><Table.Cell>锦囊妙计客户端</Table.Cell><Table.Cell>{state.version || "读取中"}</Table.Cell><Table.Cell>当前客户端版本</Table.Cell></Table.Row>
                              {state.versions?.map(item => <Table.Row key={item.name}><Table.Cell>{item.name}</Table.Cell><Table.Cell>{item.version || "不可用"}</Table.Cell><Table.Cell>{item.detail}</Table.Cell></Table.Row>)}
                            </Table.Body>
                          </Table.Content>
                        </Table.ScrollContainer>
                      </Table>
                    </section>}
                    <div className="settings-grid" key={state.section}>
                      {state.section === "Experimental" && <ViewportSettings />}
                      {cards.map((node) => (
                        <NodeView node={node} key={node.id} />
                      ))}
                    </div>
                    </>
                  )}
                </div>
              </main>
              <footer className="settings-footer">
                <Alert className="settings-save-alert" status={feedbackStatus} role="status" aria-live="polite" aria-busy={busy}>
                  <Alert.Indicator />
                  <Alert.Content>
                    <Alert.Title>{feedbackTitles[feedbackStatus]}</Alert.Title>
                    <Alert.Description>{busy ? "正在处理，请稍候。 " : ""}{state.status}{state.savedAt && feedbackStatus === "success" ? ` · ${new Date(state.savedAt).toLocaleTimeString("zh-CN", { hour12: false })}` : ""}</Alert.Description>
                  </Alert.Content>
                </Alert>
                <Button
                  size="sm"
                  variant="ghost"
                  onPress={() => send("settings.retry")}
                  isDisabled={busy || state.persistencePhase !== "failed"}
                >
                  重试保存
                </Button>
                <Button
                  size="sm"
                  variant="secondary"
                  onPress={() => send("terminal.toggle")}
                >
                  {state.terminal === "closed" ? "运行终端" : "收起终端"}
                </Button>
              </footer>
            </Sidebar.Main>
          </Sidebar.Provider>
        </div>
        {state.terminal === "inline" && <div ref={inlineTerminal} className="inline-terminal-host"><Terminal /></div>}
      </div>
      {state.dialog && (
        <Modal.Backdrop
          isOpen
          onOpenChange={(open) => {
            if (!open) respond("close");
          }}
        >
          <Modal.Container size="md">
              <Modal.Dialog>
                <Modal.CloseTrigger />
                <Modal.Header>
                  <Modal.Heading>{state.dialog.title}</Modal.Heading>
                </Modal.Header>
                <Modal.Body>
                  {state.dialog.nodes.map((n) => (
                    <NodeView key={n.id} node={n} />
                  ))}
                </Modal.Body>
                <Modal.Footer>
                  <Button autoFocus
                    variant="secondary"
                    onPress={() => respond("close")}
                  >
                    {state.dialog.close || "取消"}
                  </Button>
                  {state.dialog.secondary && (
                    <Button
                      variant="danger-soft"
                      onPress={() => respond("secondary")}
                    >
                      {state.dialog.secondary}
                    </Button>
                  )}
                  {state.dialog.primary && (
                    <Button
                      onPress={() => respond("primary")}
                    >
                      {state.dialog.primary}
                    </Button>
                  )}
                </Modal.Footer>
              </Modal.Dialog>
          </Modal.Container>
        </Modal.Backdrop>
      )}
      <Notifications />
    </>
  );
}
