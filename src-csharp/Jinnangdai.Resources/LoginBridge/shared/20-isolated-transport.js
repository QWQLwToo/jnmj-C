  function isolatedRequest(a, url, image = false, options = {}) {
    active(a);
    const stage = options.stage || 'xiaomi_qr';
    a.stage = stage;
    const started = performance.now();
    const diagnostic = requestDiagnostic(a, stage, url, options.body === undefined ? 'GET' : 'POST', 'GM_MANUAL_ANONYMOUS');
    return new Promise((resolve, reject) => {
      let done = false, handle;
      const finish = (error, result) => {
        if (done) return;
        done = true; a.requests.delete(cancel);
        record(stage, started, result?.status || 0, error?.message);
        if (error) reject(error); else resolve(result);
      };
      const cancel = () => { finish(failure('REQUEST_CANCELLED', stage)); handle?.abort(); };
      a.requests.add(cancel);
      try {
        // The initiating flow owns its cookies. Browser account cookies can
        // otherwise skip QR confirmation and redirect straight to OAuth.
        handle = GM_xmlhttpRequest({method: options.body === undefined ? 'GET' : 'POST', url, redirect: 'manual', anonymous: true,
          timeout: Math.min(options.timeout || 20000, Math.max(1, a.expires - Date.now())), nocache: true, cookieScope: a.state,
          responseType: image ? 'arraybuffer' : 'text', cookie: a.cookies.header(url),
          headers: {Accept: image ? 'image/png' : '*/*', 'Content-Type': options.json ? 'application/json' : 'application/x-www-form-urlencoded', ...options.headers},
          data: options.body === undefined ? undefined : options.raw ? options.body :
            options.json ? JSON.stringify(options.body) : new URLSearchParams(options.body).toString(),
          onload: r => {
            if (done) return;
            try {
              active(a);
              assert((r.finalUrl || url) === url, 'REDIRECT_TRANSPORT_UNAVAILABLE', stage);
              assert(r.status >= 200 && r.status < 400, 'HTTP_' + r.status, stage);
              if (image) {
                const bytes = new Uint8Array(r.response || []);
                assert(r.status === 200 && bytes.length > 8 && bytes.length <= 262144 &&
                  [137, 80, 78, 71, 13, 10, 26, 10].every((v, i) => bytes[i] === v),
                  'QR_IMAGE_INVALID', stage);
              } else {
                if (r.status >= 300 && r.responseText == null) r.responseText = '';
                assert(typeof r.responseText === 'string' && r.responseText.length <= 524288,
                  'RESPONSE_TOO_LARGE', stage);
              }
              a.cookies.read(r.responseHeaders || '', url);
              diagnostic('onload', r); finish(null, r);
            } catch (error) { diagnostic('onload', r, error); finish(error, r); }
          },
          onerror: r => { const e = failure('NETWORK_ERROR', stage); diagnostic('onerror', r, e); finish(e, r); },
          ontimeout: r => { const e = failure('REQUEST_TIMEOUT', stage); diagnostic('ontimeout', r, e); finish(e, r); },
          onabort: r => { const e = failure('REQUEST_CANCELLED', stage); diagnostic('onabort', r, e); finish(e, r); }
        });
      } catch (cause) {
        const error = failure('GM_REQUEST_UNAVAILABLE', stage);
        diagnostic('throw', {message: cause?.message}, error); finish(error);
      }
    });
  }
