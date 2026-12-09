const vm = require('node:vm'), assert = require('node:assert/strict');
let script = '';
process.stdin.setEncoding('utf8'); process.stdin.on('data', value => script += value);
process.stdin.on('end', async () => {
  try {
    const messages = [], timers = new Map(); let timerId = 0;
    class Target {
      constructor() { this.listeners = new Map(); this.properties = new Map(); }
      addEventListener(type, fn, options) {
        if (!fn) return;
        const list = this.listeners.get(type) || [];
        if (!list.some(item => item.fn === fn && !!item.options === !!options)) list.push({fn, options});
        this.listeners.set(type, list);
      }
      removeEventListener(type, fn) { this.listeners.set(type, (this.listeners.get(type) || []).filter(item => item.fn !== fn)); }
    }
    class Element extends Target {
      constructor(id, tag = 'button') { super(); this.id = id; this.tag = tag; this.secret = false; }
      matches(selectors) { return selectors.split(',').some(selector => {
        selector = selector.trim();
        return selector === '#' + this.id || selector === this.tag || selector === 'input[type="password"]' && this.secret;
      }); }
      closest() { return null; }
    }
    class Doc extends Target { querySelector() { return true; } }
    class Win extends Target {}
    for (const prototype of [Element.prototype, Doc.prototype, Win.prototype]) {
      for (const property of ['onclick','onchange','onkeydown','onmousedown']) Object.defineProperty(prototype, property, {
        configurable: true, get() { return this.properties.get(property); }, set(value) { this.properties.set(property, value); },
      });
    }
    const document = new Doc(), window = new Win();
    Object.assign(window, { __JND_REPORT_TOKEN:'document1', __JND_INJECTED_COMPONENTS:{runtime:true,daxiaochao:true},
      chrome:{webview:{postMessage:message => messages.push(message)}},
      setTimeout:(fn, delay) => { const id = ++timerId; timers.set(id, {fn,delay}); return id; },
    });
    const sandbox = {window, document, EventTarget:Target, Element, HTMLElement:Element, Document:Doc, Window:Win,
      clearTimeout:id => timers.delete(id), Promise, console};
    vm.createContext(sandbox); vm.runInContext(script, sandbox);
    const drain = async (deadline = false) => {
      await Promise.resolve(); await Promise.resolve();
      for (const [id,timer] of [...timers]) if (deadline || timer.delay === 0) { timers.delete(id); timer.fn(); }
      await Promise.resolve(); await Promise.resolve();
    };
    function fire(target, type = 'click', extra = {}) {
      const path = [target, new Element(target.owner || 'jnd-panel', 'div'), document, window];
      const event = {isTrusted:true, type, target, composedPath:() => path, ...extra};
      for (const item of document.listeners.get(type) || []) if (item.options === true) item.fn.call(document,event);
      for (const node of path) {
        for (const item of node.listeners.get(type) || []) if (node !== document || item.options !== true) {
          try { typeof item.fn === 'function' ? item.fn.call(node,event) : item.fn.handleEvent(event); } catch (_) {}
        }
        try { node.properties?.get('on'+type)?.call(node,event); } catch (_) {}
      }
      return event;
    }
    function pair(start, result, action, source='jinnangdai') {
      const list = messages.slice(start);
      assert.equal(list.length,2); assert.equal(list[0].result,'accepted'); assert.equal(list[1].result,result);
      assert.equal(list[0].operationId,list[1].operationId); assert.equal(list[0].action,action);
      assert.equal(list[1].source,source); assert.equal(list[1].phase,'completed');
      assert(!JSON.stringify(list).includes('SECRET'));
    }
    for (const owner of ['jnd-panel','bgDiv']) {
      const source = owner === 'bgDiv' ? 'daxiaochao' : 'jinnangdai';
      for (const type of ['click','change']) {
        const target = new Element('control', type === 'change' ? 'input' : 'button'); target.owner = owner;
        let called = 0; target.addEventListener(type,function() { assert.equal(this,target); called++; });
        const start = messages.length; fire(target,type); await drain();
        assert.equal(called,1); pair(start,'success',type === 'change' ? 'configure' : 'activate-control',source);
      }
    }
    for (const result of ['success','failure']) {
      const target = new Element('jnd-dot'); let resolve, reject;
      target.onclick = () => new Promise((a,b) => { resolve=a; reject=b; });
      const start = messages.length; fire(target); await drain(); assert.equal(messages.length,start+1);
      if (result === 'success') resolve(); else reject(new Error('SECRET'));
      await drain(); pair(start,result,'toggle-panel');
    }
    const bad = new Element('bad'); bad.addEventListener('click',() => { throw new Error('SECRET'); });
    let start = messages.length; fire(bad); await drain(); pair(start,'failure','activate-control');
    const removed = new Element('removed'); const callback = () => { throw new Error('removed listener ran'); };
    removed.addEventListener('click',callback); removed.removeEventListener('click',callback);
    start = messages.length; fire(removed); await drain(); assert.equal(messages.length,start);
    const secret = new Element('password','input'); secret.secret=true;
    start = messages.length; fire(secret,'change'); fire(bad,'click',{isTrusted:false}); await drain(); assert.equal(messages.length,start);
    const shortcut = new Element('shortcut'); shortcut.addEventListener('keydown',() => {});
    start = messages.length; fire(shortcut,'keydown',{code:'Space'}); await drain(); pair(start,'success','shortcut','daxiaochao');
    const inline = new Element('inline'); inline.properties.set('onclick',() => {});
    start = messages.length; fire(inline); await drain(); pair(start,'success','activate-control');
    inline.properties.set('onclick',() => { throw new Error('SECRET'); });
    start = messages.length; fire(inline); await drain(); pair(start,'failure','activate-control');
    const objectListener = new Element('object');
    objectListener.addEventListener('mousedown',{handleEvent() { assert.equal(this.mark,true); },mark:true});
    start = messages.length; fire(objectListener,'mousedown'); await drain(); pair(start,'success','activate-control');
    const timeout = new Element('timeout'); timeout.onclick = () => new Promise(() => {});
    start = messages.length; fire(timeout); await drain(true); pair(start,'failure','activate-control');
    const pending = new Element('pending'); pending.onclick = () => new Promise(() => {});
    start = messages.length; fire(pending); window.__JND_COMPONENT_OPERATIONS_DISPOSE(); await drain(); pair(start,'cancelled','activate-control');
    let removedAfterDispose = 0;
    const reusable = new Element('reusable'), reusableListener = () => removedAfterDispose++;
    reusable.addEventListener('click',reusableListener); reusable.removeEventListener('click',reusableListener);
    fire(reusable); await drain(); assert.equal(removedAfterDispose,0);
    const addHook = Target.prototype.addEventListener, removeHook = Target.prototype.removeEventListener;
    window.__JND_REPORT_TOKEN = 'document2'; vm.runInContext(script,sandbox);
    assert.equal(Target.prototype.addEventListener,addHook); assert.equal(Target.prototype.removeEventListener,removeHook);
    start = messages.length; fire(bad); await drain(); pair(start,'failure','activate-control');
    assert(messages[start].operationId.startsWith('document2:'));
    bad.removeEventListener('click',callback); // unrelated listener must not remove existing callback
    window.__JND_COMPONENT_OPERATIONS_DISPOSE();
    start=messages.length; fire(inline); await drain(); assert.equal(messages.length,start);
    console.log('COMPONENT_OPERATIONS_PASSED: sync/Promise success and rejection, throw, both sources, configure/panel/shortcut, inline, removed-listener exclusion, secret/untrusted exclusion, timeout and teardown');
  } catch (error) { console.error(error); process.exitCode=1; }
});
