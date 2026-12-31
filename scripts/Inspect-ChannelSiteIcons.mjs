// Read-only discovery of icons declared by official provider sites.
const pages = {
  sanguosha: "https://web.sanguosha.com/login/x/index", "4399": "https://my.4399.com/yxsgs/",
  qqgame: "https://qqgame.qq.com/", baidu: "https://wan.baidu.com/", "360": "https://wan.360.cn/",
  wegame: "https://www.wegame.com.cn/", bilibili: "https://www.bilibili.com/", steam: "https://store.steampowered.com/",
  qq: "https://im.qq.com/", oppo: "https://www.oppo.com/cn/", xiaomi: "https://www.mi.com/",
  vivo: "https://www.vivo.com.cn/", huawei: "https://consumer.huawei.com/cn/", honor: "https://www.honor.com/cn/",
};
await Promise.all(Object.entries(pages).map(async ([id, url]) => {
  try {
    const response = await fetch(url, { signal: AbortSignal.timeout(15000) });
    const html = await response.text();
    const links = html.match(/<link\b[^>]*>/gi)?.filter(link => /icon/i.test(link)).slice(0, 8);
    console.log(JSON.stringify({ id, status: response.status, page: response.url, links }));
  } catch (error) { console.log(JSON.stringify({ id, error: error.message })); }
}));
