using System;
using System.Diagnostics;
using System.Text.Json;
using System.Threading.Tasks;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class RuntimeFrameCoordinatorTests
{
    [Theory]
    [InlineData("nested")]
    [InlineData("origins")]
    [InlineData("spoof")]
    [InlineData("replace")]
    [InlineData("detach")]
    [InlineData("heartbeat")]
    [InlineData("dispose")]
    [InlineData("child")]
    [InlineData("top-runtime")]
    [InlineData("bounded")]
    public async Task LightweightShellCoordinatesOnlyLiveGameDocuments(string mode)
    {
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, UseShellExecute = false };
        start.ArgumentList.Add("--unhandled-rejections=strict");
        start.ArgumentList.Add("-e");
        start.ArgumentList.Add(Harness);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { mode, script = RuntimeFrameCoordinatorScript.Install }));
        process.StandardInput.Close();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
        catch (TimeoutException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); throw; }
        Assert.True(process.ExitCode == 0, await stderr + await stdout);
    }

    private const string Harness = """
    const vm=require('node:vm'),assert=require('node:assert/strict');
    let input='';process.stdin.on('data',x=>input+=x);
    process.stdin.on('end',()=>{try{
        const {script,mode}=JSON.parse(input),events=new Map(),timers=new Set(),sent=[];
        const source=name=>({name,frames:[],postMessage:(data,origin)=>sent.push({name,data,origin})});
        const a=source('a'),b=source('b'),middle=source('middle');middle.frames.push(a,b);
        const c=vm.createContext({URL,console,location:new URL('https://my.4399.com/yxsgs/'),frames:[middle],
            setInterval:fn=>{timers.add(fn);return fn;},clearInterval:fn=>timers.delete(fn),
            addEventListener:(n,fn)=>{if(!events.has(n))events.set(n,new Set());events.get(n).add(fn);},
            removeEventListener:(n,fn)=>events.get(n)?.delete(fn),postMessage:(data,origin)=>sent.push({name:'top',data,origin})});
        vm.runInContext('window=globalThis;self=window;top=window;',c);
        const fire=(n,data)=>{for(const fn of [...events.get(n)||[]])fn(data);};
        const candidate=(src,id,score=100,origin='https://game.4399iw2.com',disposed=false)=>
            fire('message',{source:src,origin,data:{type:'jnd:dot-frame-candidate',instanceId:id,score,disposed}});
        if(mode==='child')vm.runInContext('top={};',c);
        vm.runInContext(script,c);const coordinator=c.__JND_DOT_FRAME_COORD;
        if(mode==='child'){
            assert.equal(coordinator,undefined);assert.equal(timers.size,0);
            assert(c.__JND_HOST_FRAME_COORDINATOR.allowsOrigin('https://my.4399.com'));
        }else if(mode==='origins'){
            for(const origin of ['https://my.4399.com','https://web.sanguosha.com','https://game.4399iw2.com','https://qqgame.qq.com',
                'https://wan.baidu.com','https://sgsszn.wan.360.cn','https://app1107877410.qqopenapp.com'])assert(c.__JND_HOST_FRAME_COORDINATOR.allowsOrigin(origin),origin);
            for(const origin of ['null','data:text/html,fixture','https://web.sanguosha.com.evil.test','https://my.4399.com.evil.test',
                'https://name:secret@web.sanguosha.com','https://unknown.qqopenapp.com','http://127.0.0.1'])assert.equal(c.__JND_HOST_FRAME_COORDINATOR.allowsOrigin(origin),false,origin);
        }else if(mode==='nested'){
            candidate(a,'first');assert.equal(sent.at(-1).name,'a');assert.equal(sent.at(-1).data.visible,true);
            assert.equal(sent.at(-1).origin,'https://game.4399iw2.com');assert.equal(c.__JND,undefined);
            vm.runInContext(script,c);assert.equal(timers.size,1);assert.equal(events.get('message').size,1);
            candidate(b,'second',150);assert.equal(sent.at(-1).name,'a');assert.equal(sent.at(-1).data.visible,false);
        }else if(mode==='spoof'){
            candidate(a,'valid');const stranger=source('external');
            candidate(stranger,'stranger',200);candidate(b,'invalid',200,'https://evil.test');
            candidate(b,'valid',200);candidate(b,'valid',200,'https://game.4399iw2.com',true);
            assert.equal(coordinator.candidates.size,1);assert.equal(coordinator.candidates.get('valid').source,a);
            candidate(a,'x'.repeat(129));assert.equal(coordinator.candidates.size,1);
        }else if(mode==='replace'){
            candidate(a,'old');candidate(a,'new');assert.equal(coordinator.candidates.has('old'),false);
            candidate(a,'old',100,'https://game.4399iw2.com',true);assert.equal(coordinator.candidates.has('new'),true);
            candidate(b,'peer');assert.equal(sent.filter(x=>x.name==='a').at(-1).data.visible,true,'equal scores must not flicker');
        }else if(mode==='detach'){
            candidate(a,'first',150);candidate(b,'second',100);middle.frames.shift();
            for(const timer of timers)timer();assert.equal(coordinator.candidates.size,1);
            assert.equal(sent.at(-1).name,'b');assert.equal(sent.at(-1).data.visible,true);
        }else if(mode==='heartbeat'){
            candidate(a,'first');const count=sent.length;for(let i=0;i<100;i++)for(const timer of timers)timer();
            assert.equal(coordinator.candidates.size,1);assert.equal(sent.length,count,'no polling notification loop');
        }else if(mode==='dispose'){
            candidate(a,'first');fire('pagehide',{persisted:true});assert.equal(timers.size,1);
            fire('pagehide',{});assert.equal(timers.size,0);assert.equal(coordinator.candidates.size,0);
            assert.equal(events.get('message').size,0);assert.equal(c.__JND_DOT_FRAME_COORD,undefined);
            coordinator.dispose();coordinator.upsert(a,{instanceId:'late'},'https://game.4399iw2.com');assert.equal(coordinator.candidates.size,0);
        }else if(mode==='top-runtime'){
            vm.runInContext("__JND_DOT_FRAME_COORD.upsert(window,{instanceId:'top',score:20},location.origin)",c);
            assert.equal(sent.at(-1).name,'top');candidate(a,'game',120);
            assert.equal(sent.filter(x=>x.name==='top').at(-1).data.visible,false);
        }else if(mode==='bounded'){
            c.frames=[];
            for(let i=0;i<80;i++){const child=source('child'+i);c.frames.push(child);candidate(child,'child'+i);}
            assert.equal(coordinator.candidates.size,64);
        }
        process.stdout.write('OK runtime frame coordinator '+mode);
    }catch(e){console.error(e);process.exitCode=1;}});
    """;
}
