# 渠道登录桥

`bundle.json` 明确规定模块顺序，构建时由 `LoginBridgeBundle` 组装为 `../Payload/unified-login.user.js` 并加密嵌入资源 DLL。各渠道保留原有协议和授权步骤，共用 C# WebView2/GM 请求宿主。

修改对应的 `channels/*.js`；公共运输、取消、回调和调度逻辑位于 `shared/`。不要只改生成的 payload，否则下次构建会覆盖。

开发源码回退也直接组装这些模块。发布目录只包含编译后的资源，模块文件不单独分发。C# 测试中的 `Fixtures/unified-login.cjs` 使用最终内嵌脚本，覆盖所有渠道的请求边界、账号绑定、状态恢复、超时和取消。

实网验证宿主：`Jinnangdai.WebViewSmoke . qq wx bilibili steam oppo xiaomi vivo huawei honor --web-logins`。它只请求二维码、检查官方授权页；真实扫码与登录后游戏状态由用户验收。

vivo 的 Web 登录携带 `packageName=com.yoka.sgstenth.vivo`，用于不共享 Cookie 的独立授权配置；多子账号只接受唯一的 `lastLogin` 记录，存在歧义时请用官方页面选择，不自行猜测账号。
