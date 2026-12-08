  function md5(text) {
    const bytes = new TextEncoder().encode(text);
    const length = Math.ceil((bytes.length + 9) / 64) * 64;
    const buffer = new Uint8Array(length); buffer.set(bytes); buffer[bytes.length] = 128;
    const view = new DataView(buffer.buffer);
    view.setUint32(length - 8, (bytes.length * 8) >>> 0, true);
    view.setUint32(length - 4, Math.floor(bytes.length / 0x20000000), true);
    const shift = [[7, 12, 17, 22], [5, 9, 14, 20], [4, 11, 16, 23], [6, 10, 15, 21]];
    let h0 = 0x67452301, h1 = 0xefcdab89, h2 = 0x98badcfe, h3 = 0x10325476;
    for (let offset = 0; offset < length; offset += 64) {
      let a = h0, b = h1, c = h2, d = h3;
      for (let i = 0; i < 64; i++) {
        const round = i >>> 4;
        const f = round === 0 ? (b & c) | (~b & d) : round === 1 ? (d & b) | (~d & c) :
          round === 2 ? b ^ c ^ d : c ^ (b | ~d);
        const index = round === 0 ? i : round === 1 ? (5 * i + 1) % 16 : round === 2 ? (3 * i + 5) % 16 : (7 * i) % 16;
        const k = Math.floor(Math.abs(Math.sin(i + 1)) * 0x100000000);
        const sum = (a + f + k + view.getUint32(offset + index * 4, true)) | 0;
        const n = shift[round][i % 4];
        const next = (b + ((sum << n) | (sum >>> (32 - n)))) | 0;
        a = d; d = c; c = b; b = next;
      }
      h0 = (h0 + a) | 0; h1 = (h1 + b) | 0; h2 = (h2 + c) | 0; h3 = (h3 + d) | 0;
    }
    return [h0, h1, h2, h3].map(n => [0, 8, 16, 24].map(s =>
      ((n >>> s) & 255).toString(16).padStart(2, '0')).join('')).join('');
  }
  // Source: Steam Community CLSTAMP 11009756, login chunk
  // 45f3a40d35b495ce0fbb (2026-09-21). QR -> poll -> jwt/finalizelogin ->
  // community transfer -> application OAuth. Browser JWTs are never SGS tokens.
  // SGS source: vivo 1.0.343, SteamLoginManager / SteamWebviewLoginDlg.
  function steamOAuthURL(state) {
    return queryURL('https://steamcommunity.com/oauth/login',
      {mobileminimal: '1', response_type: 'token', client_id: STEAM_APP, state});
  }
  function responseHeader(headers, name) {
    return String(headers || '').split(/\r?\n/).find(line => line.toLowerCase().startsWith(name.toLowerCase() + ':'))?.slice(name.length + 1).trim() || '';
  }
  // Official QRC component at account.xiaomi.com, checked 2026-09-29.
  // OAuth binding: WebLogin in com.yoka.sgstenth.mi 1.0.343. The registered
  // HTTP callback is metadata only; redirects are validated before requesting.
