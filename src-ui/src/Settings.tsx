import { WindowDock } from "./WindowDock";
import { useEffect, useMemo, useState } from "react";
import {
  Button,
  Card,
  Chip,
  Input,
  Modal,
  Switch,
  TextField,
} from "@heroui/react";
import { EmptyState } from "@heroui-pro/react/empty-state";
import { ItemCard } from "@heroui-pro/react/item-card";
import { Segment } from "@heroui-pro/react/segment";
import { Sidebar } from "@heroui-pro/react/sidebar";
import {
  send,
  useHost,
  type Node,
} from "./bridge";
import { NodeView } from "./NodeView";
import { Notifications } from "./Notifications";
import { ViewportSettings } from "./ViewportSettings";
import { Terminal } from "./Terminal";
const sections = [
  {
    id: "General",
    label: "常规与启动",
    description: "让客户端按你的习惯工作。",
  },
  {
    id: "Appearance",
    label: "界面与主题",
    description: "选择舒适的外观，立即应用。",
  },
  {
    id: "Accounts",
    label: "账号与登录",
    description: "你的账号，各归其位。一张卡片即可继续登录。",
  },
  {
    id: "Experimental",
    label: "游戏显示",
    description: "为当前屏幕调整清晰度与画面比例。",
  },
  {
    id: "Plugins",
    label: "脚本与插件",
    description: "管理已安装的扩展与每个游戏标签的运行状态。",
  },
  {
    id: "Performance",
    label: "性能与诊断",
    description: "控制资源使用，查看真实的运行状态。",
  },
  {
    id: "Permissions",
    label: "隐私与权限",
    description: "按需允许网页使用设备与系统能力。",
  },
  {
    id: "Updates",
    label: "更新与关于",
    description: "客户端、运行组件与更新渠道。",
  },
  {
    id: "Experiments",
    label: "实验性功能",
    description: "为你的牌局与大厅选择专属背景。",
  },
];
const nodeText = (node: Node): string =>
  [node.heading, node.text, ...(node.children || []).map(nodeText)].filter(Boolean).join(" ");
function Theme({ theme, animations }: { theme: string; animations: boolean }) {
  useEffect(() => {
    const media = matchMedia("(prefers-color-scheme: dark)");
    const sync = () =>
      document.documentElement.classList.toggle(
        "dark",
        theme === "Dark" || (theme === "System" && media.matches),
      );
    sync();
    media.addEventListener("change", sync);
    return () => media.removeEventListener("change", sync);
  }, [theme]);
  useEffect(() => {
    document.documentElement.dataset.motion = animations ? "on" : "off";
  }, [animations]);
  return null;
}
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
  const state = useHost(),
    [query, setQuery] = useState(""),
    [accountQuery, setAccountQuery] = useState(""),
    [pluginTab, setPluginTab] = useState("installed"),
    [url, setUrl] = useState(""),
    [visibleAccounts, setVisibleAccounts] = useState(24);
  const active = sections.find((s) => s.id === state.section) || sections[0];
  useEffect(() => {
    if (!state.marketEnabled) setPluginTab("installed");
  }, [state.marketEnabled]);
  useEffect(() => {
    document.querySelector(".settings-scroll")?.scrollTo({ top: 0 });
    setVisibleAccounts(24);
  }, [state.section]);
  const cards = state.nodes.filter(
    (n) =>
      n.kind !== "hero-header" &&
      (!query || nodeText(n).toLowerCase().includes(query.toLowerCase())),
  );
  const matching = sections.filter((s) => s.label.includes(query));
  const accounts = state.accounts.filter((a) =>
    `${a.nick} ${a.channel}`.toLowerCase().includes(accountQuery.toLowerCase()),
  );
  const nav = (s: string) => {
    setQuery("");
    send("navigate", { section: s });
  };
  const menu = (
    <Sidebar.Menu aria-label="设置分类">
      {sections.map((s) => (
        <Sidebar.MenuItem
          id={s.id}
          key={s.id}
          textValue={s.label}
          isCurrent={state.section === s.id}
          onAction={() => nav(s.id)}
        >
          <Sidebar.MenuLabel>{s.label}</Sidebar.MenuLabel>
        </Sidebar.MenuItem>
      ))}
    </Sidebar.Menu>
  );
  return (
    <>
      <Theme theme={state.theme} animations={state.animations} />
      <div className="settings-frame" data-terminal={state.terminal}>
        <div className="settings-workspace">
          <WindowDock title="设置 · 锦囊妙计" />
          <Sidebar.Provider className="settings-layout" defaultOpen>
            <Sidebar className="settings-sidebar">
              <Sidebar.Header>
                <div className="brand">
                  <div>
                    <strong>锦囊妙计</strong>
                    <span>客户端设置</span>
                  </div>
                </div>
              </Sidebar.Header>
              <Sidebar.Content>
                <Sidebar.Group>{menu}</Sidebar.Group>
              </Sidebar.Content>
              <Sidebar.Footer>
                <p className="sidebar-note">偏好设置自动保存</p>
                <span className="version">{state.version}</span>
              </Sidebar.Footer>
            </Sidebar>
            <Sidebar.Mobile>
              <Sidebar.Header>
                <strong>客户端设置</strong>
              </Sidebar.Header>
              <Sidebar.Content>
                <Sidebar.Group>{menu}</Sidebar.Group>
              </Sidebar.Content>
            </Sidebar.Mobile>
            <Sidebar.Main className="settings-main">
              <header className="settings-topbar">
                <Sidebar.Trigger />
                <span>
                  偏好设置 <span className="crumb">/</span> {active.label}
                </span>
                <TextField
                  aria-label="搜索设置"
                  value={query}
                  onChange={setQuery}
                >
                  <Input placeholder="搜索设置…" />
                </TextField>
              </header>
              <main className="settings-scroll">
                <div className="settings-content">
                  <header className="page-heading">
                    <div>
                      <p className="eyebrow">你的客户端 · 你的偏好</p>
                      <h1>{active.label}</h1>
                      <p>{active.description}</p>
                    </div>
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
                  {state.section === "Accounts" && (
                    <section className="account-section">
                      <div className="section-heading">
                        <div>
                          <h2>
                            凭据箱 <span>{accounts.length}</span>
                          </h2>
                          <p>只显示昵称。登录信息由 Windows 加密保存在本机。</p>
                        </div>
                        <TextField
                          aria-label="搜索账号昵称或渠道"
                          value={accountQuery}
                          onChange={setAccountQuery}
                        >
                          <Input placeholder="搜索昵称或渠道" />
                        </TextField>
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
                        <Segment.Item
                          id="market"
                          isDisabled={!state.marketEnabled}
                        >
                          插件市场
                        </Segment.Item>
                      </Segment>
                      {pluginTab === "market" ? (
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
                                isDisabled={!url.trim()}
                              >
                                从链接安装
                              </Button>
                              <Button
                                variant="secondary"
                                onPress={() => send("plugin.install")}
                              >
                                选择本地脚本
                              </Button>
                            </div>
                          </Card.Content>
                        </Card>
                      ) : (
                        <>
                          <ItemCard className="market-plugin">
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
                          </ItemCard>
                          <div className="section-heading">
                            <div>
                              <h2>
                                自定义插件 <span>{state.plugins.length}</span>
                              </h2>
                              <p>
                                紧凑卡片，按需启用；运行中的牌局保持当前状态。
                              </p>
                            </div>
                            <Button
                              size="sm"
                              variant="secondary"
                              onPress={() => send("plugin.install")}
                            >
                              添加脚本
                            </Button>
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
                              text="选择本地 .js 文件，或使用下方链接安装入口。"
                            />
                          )}
                        </>
                      )}
                    </>
                  )}
                  {(state.section !== "Plugins" ||
                    pluginTab === "installed") && (
                    <div className="settings-grid" key={state.section}>
                      {state.section === "Experimental" && <ViewportSettings />}
                      {cards.map((node) => (
                        <NodeView node={node} key={node.id} />
                      ))}
                    </div>
                  )}
                </div>
              </main>
              <footer className="settings-footer">
                <span role="status">
                  {state.status}{state.savedAt && !state.status.includes("失败") && !state.status.includes("正在保存") ? ` · ${new Date(state.savedAt).toLocaleTimeString("zh-CN", { hour12: false })}` : ""}
                </span>
                <Button
                  size="sm"
                  variant="ghost"
                  onPress={() => send("settings.retry")}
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
        {state.terminal === "inline" && <Terminal />}
      </div>
      {state.dialog && (
        <Modal
          isOpen
          onOpenChange={(open) => {
            if (!open) send("dialog", { result: "close" });
          }}
        >
          <Modal.Backdrop>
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
                  <Button
                    variant="secondary"
                    onPress={() => send("dialog", { result: "close" })}
                  >
                    {state.dialog.close || "取消"}
                  </Button>
                  {state.dialog.secondary && (
                    <Button
                      variant="danger-soft"
                      onPress={() => send("dialog", { result: "secondary" })}
                    >
                      {state.dialog.secondary}
                    </Button>
                  )}
                  {state.dialog.primary && (
                    <Button
                      onPress={() => send("dialog", { result: "primary" })}
                    >
                      {state.dialog.primary}
                    </Button>
                  )}
                </Modal.Footer>
              </Modal.Dialog>
            </Modal.Container>
          </Modal.Backdrop>
        </Modal>
      )}
      <Notifications />
    </>
  );
}
