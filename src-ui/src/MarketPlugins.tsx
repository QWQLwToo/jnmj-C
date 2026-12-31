import { Alert, Button, Card, Chip, Switch } from "@heroui/react";
import { send, useHost } from "./bridge";

export function MarketPlugins({ installedOnly = false }: { installedOnly?: boolean }) {
  const state = useHost();
  const market = state.market;
  const busy = Boolean(state.busyAction || state.dialog);
  const plugins = (market?.plugins ?? []).filter(plugin => installedOnly ? plugin.installed : plugin.available);
  return <section className="market-list" aria-label={installedOnly ? "已安装市场插件" : "锦囊袋插件市场"}>
    <div className="section-heading">
      <div><h2>{installedOnly ? "锦囊袋插件" : "锦囊袋插件市场"}</h2>
        <p>{market?.online ? "与游戏内市场实时同步" : "打开游戏后同步市场目录和运行状态"}
          {market?.version && market.version !== "0.0.0" ? " · 锦囊袋 " + market.version : ""}
          {market?.syncedAt && !market.online ? " · 上次同步 " + new Date(market.syncedAt).toLocaleString() : ""}</p></div>
    </div>
    {market?.error && <Alert status="danger"><Alert.Content><Alert.Description>{market.error}</Alert.Description></Alert.Content></Alert>}
    <div className="plugin-grid">
      {plugins.map(plugin => <Card key={plugin.id} className="plugin-card market-entry">
        <Card.Header><div><Card.Title>{plugin.name}</Card.Title><Card.Description>{plugin.version || "版本待同步"}</Card.Description></div>
          <Chip size="sm" variant="soft" color={plugin.installed && plugin.enabled ? "success" : "default"}>
            {plugin.installed ? plugin.enabled ? "已启用" : "已停用" : "未安装"}
          </Chip></Card.Header>
        <Card.Content><p>{plugin.description}</p>
          <p className="update-help">{!plugin.available ? "当前目录未提供此插件，已保留安装记录" : plugin.status || "等待游戏页面回报运行状态"}</p>
        </Card.Content>
        <Card.Footer className="actions">
          {plugin.installed ? <>
            <Switch aria-label={"启用 " + plugin.name} isSelected={plugin.enabled} isDisabled={busy}
              onChange={enabled => send("market.toggle", { id: plugin.id, enabled, revision: market!.revision })}>
              <Switch.Content><Switch.Control><Switch.Thumb /></Switch.Control></Switch.Content>
            </Switch>
            <Button size="sm" variant="secondary" isDisabled={busy || !plugin.available} onPress={() => send("market.update")}>更新</Button>
            <Button size="sm" variant="danger-soft" isDisabled={busy}
              onPress={() => send("market.uninstall", { id: plugin.id, revision: market!.revision })}>卸载</Button>
          </> : <Button size="sm" isDisabled={busy || !plugin.available}
            onPress={() => send("market.install", { id: plugin.id, revision: market!.revision })}>安装</Button>}
        </Card.Footer>
      </Card>)}
    </div>
    {!plugins.length && <p className="market-empty">{installedOnly ? "尚未安装市场插件，可在插件市场选择。" :
      market?.syncedAt ? "当前锦囊袋版本未提供市场插件。" : "尚无同步目录。请打开游戏，锦囊袋就绪后会自动显示插件。"}</p>}
    {!installedOnly && !market?.online && !market?.syncedAt && !plugins.length &&
      <Button variant="secondary" isDisabled={busy} onPress={() => send("market.open")}>打开游戏并同步</Button>}
  </section>;
}

