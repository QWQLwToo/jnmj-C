using System.Diagnostics;
using System.Text.Json;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public class GameInputAlignmentTests
{
    [Theory]
    [InlineData("projection")]
    [InlineData("stage-transform")]
    [InlineData("parent-offset")]
    [InlineData("page-scroll")]
    [InlineData("runtime-owner")]
    [InlineData("late-engine")]
    [InlineData("engine-replacement")]
    [InlineData("canvas-replacement")]
    [InlineData("lifecycle")]
    [InlineData("upstream-wrapper")]
    [InlineData("non-game-input")]
    [InlineData("invalid-geometry")]
    [InlineData("rotated-canvas")]
    [InlineData("focus-and-composition")]
    [InlineData("idle-and-idempotence")]
    [InlineData("focused-loop")]
    public async Task FocusedEditorUsesRenderedCanvasGeometry(string scenario)
    {
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-e");
        start.ArgumentList.Add(Harness);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { script = GameInputAlignmentScript.Install, scenario }));
        process.StandardInput.Close();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15)); }
        catch (TimeoutException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); throw; }
        Assert.True(process.ExitCode == 0, await stderr + await stdout);
    }

    private const string Harness = """
        const vm=require('node:vm'),assert=require('node:assert/strict');
        let data='';process.stdin.on('data',chunk=>data+=chunk);
        process.stdin.on('end',()=>{try {
            const {script,scenario}=JSON.parse(data),events={},timers=new Map();
            let writes=0,reads=0,calls=0,next=0;
            function style(initial={}) {
                const props=new Map(Object.entries(initial).map(([k,v])=>[k,[v,'']]));
                return {getPropertyValue:k=>props.get(k)?.[0]||'',getPropertyPriority:k=>props.get(k)?.[1]||'',
                    setProperty(k,v,p=''){writes++;props.set(k,[v,p]);},removeProperty(k){writes++;props.delete(k);}};
            }
            const baseStyles={left:'999px',top:'888px',transform:'scale(1)', 'transform-origin':'50% 50%'};
            const parent={offsetWidth:1200,offsetHeight:800,clientLeft:0,clientTop:0,scrollLeft:0,scrollTop:0,
                getBoundingClientRect:()=>({left:0,top:0,width:1200,height:800})};
            let container={style:style(baseStyles),offsetParent:parent};
            let canvas={width:2000,height:1400,rect:{left:-50,top:30,width:1000,height:700},
                getBoundingClientRect(){reads++;return {...this.rect};}};
            const original=function(arg){calls++;return arg||'engine-result';};
            class Input {_syncInputTransform(arg){return original.call(this,arg);}}
            const native={isConnected:true,parentElement:container,value:'private text',selectionStart:2,selectionEnd:5,composing:true};
            const field=new Input();
            Object.assign(field,{focus:true,padding:[6,8,10,12],nativeInput:native,
                localToGlobal:p=>({x:100+p.x*2,y:200+p.y*0.75})});
            native.target=field;Input.inputElement=native;Input.inputContainer=container;
            const engine={Input,Point:class{constructor(x,y){this.x=x;this.y=y;}},stage:{_transform:{a:1,b:0,c:0,d:1,tx:0,ty:0},
                _canvasTransform:{a:1,b:0,c:0,d:1,tx:400,ty:300}}};
            const loops=new Map([[field,Input.prototype._syncInputTransform]]);
            if(scenario==='focused-loop') {
                engine.Browser={onPC:true};
                engine.systemTimer={clear:(caller,method)=>{if(loops.get(caller)===method)loops.delete(caller);},
                    frameLoop:(delay,caller,method)=>loops.set(caller,method)};
            }
            const c=vm.createContext({console,Laya:engine,document:{querySelector:()=>canvas},
                getComputedStyle:()=>({transform:'none'}),runComponent:(_,fn)=>fn(),
                addEventListener:(name,fn)=>(events[name]||=[]).push(fn),
                removeEventListener:(name,fn)=>{events[name]=(events[name]||[]).filter(f=>f!==fn);},
                setInterval:(fn,delay)=>{timers.set(++next,{fn,delay});return next;},clearInterval:id=>timers.delete(id)});
            c.window=c;
            const emit=name=>(events[name]||[]).forEach(fn=>fn());
            const poll=()=>[...timers.values()].forEach(t=>t.fn());
            const close=(a,b)=>assert(Math.abs(a-b)<1e-8,`${a} != ${b}`);
            const px=name=>parseFloat(container.style.getPropertyValue(name));
            const matrix=()=>container.style.getPropertyValue('transform').match(/[-+]?\d*\.?\d+(?:e[-+]?\d+)?/g).map(Number);
            if(scenario==='late-engine') c.Laya=null;
            vm.runInContext(script,c);
            const ctl=c.__JND_GAME_INPUT_ALIGNMENT;
            if(scenario==='projection') {
                close(px('left'),12);close(px('top'),132.25);assert.deepEqual(matrix(),[1,0,0,0.375,0,0]);
                assert.equal(container.style.getPropertyValue('transform-origin'),'0px 0px');
                assert.equal(field._syncInputTransform('forwarded'),'forwarded');
            } else if(scenario==='stage-transform') {
                Object.assign(engine.stage._transform,{a:1.5,b:0.25,c:-0.2,d:2,tx:7,ty:11});field._syncInputTransform();
                close(px('left'),26.05);close(px('top'),255.5);matrix().forEach((v,i)=>close(v,[1.5,0.25,-0.075,0.75,0,0][i]));
            } else if(scenario==='parent-offset') {
                parent.getBoundingClientRect=()=>({left:80,top:40,width:1800,height:1200});
                Object.assign(parent,{clientLeft:2,clientTop:3,scrollLeft:10,scrollTop:20});field._syncInputTransform();
                close(px('left'),-37.333333333333336);close(px('top'),78.5);
                const m=matrix();close(m[0],2/3);close(m[3],0.25);
            } else if(scenario==='page-scroll') {
                container.offsetParent=null;c.scrollX=25;c.scrollY=60;field._syncInputTransform();
                close(px('left'),37);close(px('top'),192.25);
            } else if(scenario==='runtime-owner') {
                const before=JSON.stringify(engine.stage._canvasTransform);
                c.__JND={getOfficialCanvasInputDiagnostics:()=>({available:true})};
                canvas.rect.width=500;canvas.rect.height=350;field._syncInputTransform();
                close(px('left'),-19);close(px('top'),81.125);assert.equal(JSON.stringify(engine.stage._canvasTransform),before);
            } else if(scenario==='late-engine') {
                assert.equal(ctl.binding,null);assert.equal(writes,0);c.Laya=engine;emit('mousedown');
                close(px('left'),12);assert.equal(timers.size,1);
            } else if(scenario==='engine-replacement') {
                const old=Input.prototype._syncInputTransform,oldOriginal=ctl.binding.original;
                class Replacement extends Input {_syncInputTransform(){return original.call(this);}}
                Replacement.inputElement=native;Replacement.inputContainer=container;field.__proto__=Replacement.prototype;
                c.Laya={...engine,Input:Replacement};poll();
                assert.equal(Input.prototype._syncInputTransform,oldOriginal);assert.notEqual(Replacement.prototype._syncInputTransform,old);
                close(px('left'),12);assert(ctl.binding.active);
            } else if(scenario==='canvas-replacement') {
                const oldContainer=container;
                container={style:style(baseStyles),offsetParent:parent};Input.inputContainer=container;native.parentElement=container;
                canvas={...canvas,rect:{left:20,top:40,width:2000,height:1400}};field._syncInputTransform();
                close(px('left'),144);close(px('top'),244.5);
                assert.equal(oldContainer.style.getPropertyValue('transform-origin'),'50% 50%');
            } else if(scenario==='lifecycle') {
                const original=ctl.binding.original;emit('pagehide');assert.equal(timers.size,0);
                assert.equal(events.mousedown.length,0);assert.equal(events.focusin.length,0);
                assert.equal(Input.prototype._syncInputTransform,original);assert.equal(ctl.paused,true);
                assert.equal(container.style.getPropertyValue('transform-origin'),'50% 50%');
                const count=ctl.corrections;emit('pageshow');assert.equal(timers.size,1);assert(ctl.corrections>count);
                emit('pageshow');assert.equal(timers.size,1);assert(field.focus);assert.equal(native.value,'private text');
                assert.equal(events.mousedown.length,1);assert.equal(events.focusin.length,1);
            } else if(scenario==='upstream-wrapper') {
                const host=Input.prototype._syncInputTransform;
                const upstream=function(...args){return host.apply(this,args);};Input.prototype._syncInputTransform=upstream;poll();
                const count=ctl.corrections;field._syncInputTransform();assert.equal(ctl.corrections,count+1);
                Input.prototype._syncInputTransform=upstream;emit('pagehide');assert.equal(Input.prototype._syncInputTransform,upstream);
            } else if(scenario==='non-game-input') {
                for(const property of ['focus','destroyed','native']) {
                    field.focus=property!=='focus';field.destroyed=property==='destroyed';
                    native.parentElement=property==='native'?{}:container;
                    const count=writes;field._syncInputTransform();assert.equal(writes,count);
                }
            } else if(scenario==='invalid-geometry') {
                canvas.width=0;let count=writes;field._syncInputTransform();assert.equal(writes,count);
                canvas.width=2000;field.localToGlobal=()=>({x:NaN,y:Infinity});field._syncInputTransform();assert.equal(writes,count);
            } else if(scenario==='rotated-canvas') {
                c.DOMMatrixReadOnly=class {constructor(){Object.assign(this,{is2D:true,a:0,b:1,c:-1,d:0});}};
                c.getComputedStyle=()=>({transform:'matrix(0,1,-1,0,0,0)',width:'1000px',height:'700px'});
                canvas.rect={left:20,top:40,width:700,height:1000};field._syncInputTransform();
                close(px('left'),617.75);close(px('top'),102);assert.deepEqual(matrix(),[0,1,-0.375,0,0,0]);
            } else if(scenario==='focus-and-composition') {
                for(let i=0;i<20;i++){canvas.rect.left++;field._syncInputTransform();}
                assert.equal(native.value,'private text');assert.equal(native.selectionStart,2);assert.equal(native.selectionEnd,5);
                assert(native.composing);assert(field.focus);
            } else if(scenario==='idle-and-idempotence') {
                const binding=ctl.binding,count=reads,countWrites=writes;
                for(let i=0;i<20;i++)poll();vm.runInContext(script,c);
                assert.equal(ctl.binding,binding);assert.equal(timers.size,1);assert.equal(reads,count);assert.equal(writes,countWrites);
                field._syncInputTransform();assert.equal(writes,countWrites);
            } else if(scenario==='focused-loop') {
                assert.equal(loops.get(field),Input.prototype._syncInputTransform);assert.equal(loops.size,1);
                emit('pagehide');assert.equal(loops.get(field),Input.prototype._syncInputTransform);
                emit('pageshow');assert.equal(loops.get(field),Input.prototype._syncInputTransform);assert.equal(loops.size,1);
                const count=ctl.corrections;canvas.rect.left+=70;loops.get(field).call(field);
                assert.equal(ctl.corrections,count+1);close(px('left'),82);
                field.focus=false;engine.systemTimer.clear(field,field._syncInputTransform);assert.equal(loops.size,0);
            }
            console.log('passed '+scenario);
        }catch(error){console.error(error);process.exitCode=1;}});
        """;
}
