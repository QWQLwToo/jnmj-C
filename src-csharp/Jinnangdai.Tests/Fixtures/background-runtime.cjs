// Exercise patched functions from the real bundled component. Only its string
// decoder is initialized; no component startup, browser, account or network runs.
const vm=require('node:vm'),assert=require('node:assert/strict');
let input='';process.stdin.on('data',x=>input+=x);
process.stdin.on('end',async()=>{try{
    const {original,prepared,patches}=JSON.parse(input);
    const end=original.indexOf(',window[',original.indexOf('];',original.indexOf('function a0packetlane()')));
    assert(end>0);
    const c=vm.createContext({console});
    vm.runInContext(original.slice(original.indexOf('function a0framesync('),end),c,{timeout:5000});
    const aliases=new Set(['a0framesync','a0AUDittraiL']);
    const assignments=[...original.matchAll(/\b([A-Za-z_$][\w$]*)\s*=\s*([A-Za-z_$][\w$]*)\s*[,;]/g)];
    for(let changed=true;changed;){changed=false;for(const m of assignments)if(aliases.has(m[2])&&!aliases.has(m[1])){aliases.add(m[1]);changed=true;}}
    for(const alias of aliases)c[alias]=c.a0framesync;
    const decode=code=>code.replace(/\b([A-Za-z_$][\w$]*)\((\d+)\)/g,(v,n,k)=>aliases.has(n)?JSON.stringify(c.a0framesync(+k)):v);
    function load(i){assert(prepared.includes(patches[i].New),'patch must actually be applied');return vm.runInContext('('+decode(patches[i].New)+')',c);}
    const noop=()=>{},official=[{ID:0,Name:'随机背景',IsRandomBg:true},{ID:11,Name:'拨云见日'},{ID:22,Name:'其他'}];
    let selected={kind:'host-custom',useDynamic:false,formIndex:0},clicks=0,rendered=0;
    let custom={ID:-2147483648,Name:'自定义背景',MResource:'local-poster',__jndHostKey:'1:one',__jndHostBackground:true,__jndSkinBattleBackground:true};
    Object.assign(c,{window:c,performance:{now:()=>0},
        __JND_HOST_BACKGROUND:{hasItem:()=>true,orderItems:items=>[items[0],custom,...items.slice(1)],
            filterItems:(filtered,all)=>[...all.slice(0,2),...filtered.filter(x=>!all.slice(0,2).includes(x))],
            selectItem:(_,index,item)=>{if(item.__jndHostBackground){clicks++;return true;}return false;},
            renderItem:(_,item)=>{if(item.__jndHostBackground){rendered++;return true;}return false;},
            controls:()=>true,guardSelection:()=>true},
        ZORdermAP:()=>selected,BUFfstaCK:[{id:0,name:'随机背景'},{id:11,name:'拨云见日'}],
        MIGratiONstep:{recommendedCandidates:[]},SHAdowmAP:x=>x.ID,OVErlayPOrt:x=>x.Name,JUDgestACk:'__jndSkinBattleBackground',
        zorDermAP:(items,spec)=>items.find(x=>x.ID===spec.id||x.Name===spec.name),
        SHEethoST:x=>Number(x)||0,HEArtbeATtick:{OfficialCatalog:{}},
        equIPslOT:()=>true,inpUTlaTEncy:()=>false,turNCloCK:noop,ToaSTquEUe:()=>null,SocKEtwARden:()=>selected,
        TooLTipARm:noop,repLAytAIl:x=>Number(x)||0,hovERstATe:x=>x?.ID||0,SheEThoST:()=>null,DepTHbiAS:()=>false,
        FocUSriNG:x=>x,QueSTnoDE:noop,FraMEsyNC:noop,gamMAtaBLe:x=>Number(x)||0,
        cooLDowNArm:code=>{throw Error(code);},atlASslICe:'__jndSkinBattleBackground'});
    const order=load(0),filter=load(1);
    const ordered=order(official,[],{});assert.equal(ordered[1],custom);assert.equal(ordered[2].ID,11);
    assert.equal(filter(ordered,'no-match')[1],custom,'search keeps the custom slot');
    c.metRIcbIN=order;c.teaMLeaSE=filter;c.VerTExbUFfer=load(6);c.SprINgcONfig=load(5);
    assert.equal(c.SprINgcONfig(ordered,selected),1);assert.equal(c.VerTExbUFfer(custom,selected),true);
    assert.equal(c.VerTExbUFfer(official[0],selected),false);
    const win={panel:{DataProvider:[],SetSelected(i){this.index=i;},GetSelectedData(){return this.DataProvider[this.index];},SetLocationIndex:noop,handleAutoHideScrollBar:noop}};
    c.debUFfmARk={windowLease:{win},officialItems:official,candidates:[],searchUi:{query:''},projectionStats:{attempts:0,hits:0},selectorLifecycle:{generation:1}};
    c.StaGEgaTE=()=>true;
    const project=load(9);assert(project(win));assert.equal(win.panel.DataProvider[1],custom);assert.equal(win.selectItemData,custom);
    assert(project(win));assert.equal(win.panel.DataProvider.filter(x=>x.__jndHostBackground).length,1);
    const firstProvider=win.panel.DataProvider;
    custom={...custom,__jndHostKey:'2:two',MResource:'replacement-poster'};
    assert(project(win));assert.equal(win.panel.DataProvider[1],custom,'same-length replacement must refresh the poster resource');
    assert.notEqual(win.panel.DataProvider,firstProvider);
    const unchangedProvider=win.panel.DataProvider;
    assert(project(win));assert.equal(win.panel.DataProvider,unchangedProvider,'unchanged projection reuses controls');
    official[2]={...official[2],ID:33};
    assert(project(win));assert.equal(win.panel.DataProvider[3].ID,33,'native item identities must remain distinct');
    c.debUFfmARk.searchUi.query='no-match';assert(project(win));assert.equal(win.panel.DataProvider[1],custom);
    load(7)(win,noop,1,custom);assert.equal(clicks,1);
    let rendererHook;
    Object.assign(c,{ChaRGemETer:()=>({owner:{}}),StrIPegUIde:noop,TurNPhaSE:(_,__,___,handler)=>{rendererHook=handler;return {release:noop};}});
    assert(load(8)(win.panel));rendererHook({},[custom],()=>{throw Error('game renderer must never process the local media ID');});assert.equal(rendered,1);
    load(11)({});
    // Methods installed after the module seals are consulted by already-bound
    // functions; no runtime re-registration is needed for a GM storage update.
    c.__JND_HOST_BACKGROUND.interceptRoom=()=>true;
    assert.equal(await load(4)('test'),false);
    process.stdout.write('OK bundled selector projection/search/render/click');
}catch(e){console.error(e);process.exitCode=1;}});
