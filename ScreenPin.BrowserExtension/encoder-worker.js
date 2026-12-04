import {EncoderDefaults,createEncoderConfig} from './encoder-config.js';
import {BrowserTransport} from './browser-transport.js';
let encoder,reader,transport,config,timer;
let paused=false;
let running=false,started=false,targetFps=30,nextTimestamp=null,lastKey=-Infinity;
let received=0,encoded=0,dropped=0,bytes=0,eligible=0,blocked=0,healthy=0,previousTime=0;
function reportError(message){self.postMessage({type:'error',message});}
function stopCapture(){running=false;transport?.close();reader?.cancel().catch(()=>{});}
function reportStatistics(){
    if(!running)return;
    const now=performance.now(),elapsed=(now-previousTime)/1000;
    if(elapsed<=0)return;
    const queueSize=encoder?.encodeQueueSize??0,bufferedBytes=transport?.bufferedAmount??0;
    const ratio=eligible?blocked/eligible:0;
    if(!paused&&config&&eligible){
        const levels=[10,15,20,30,45,60].filter(x=>x<=config.framerate);
        const index=levels.indexOf(targetFps);
        const previousTarget=targetFps;
        if(ratio>=0.15||queueSize>=2||bufferedBytes>=128*1024){targetFps=levels[Math.max(0,index-1)];healthy=0;}
        else if(ratio<=0.02&&queueSize===0&&bufferedBytes<32*1024){if(++healthy>=3){targetFps=levels[Math.min(levels.length-1,index+1)];healthy=0;}}
        else healthy=0;
        if(previousTarget!==targetFps)nextTimestamp=null;
    }
    self.postMessage({type:'statistics',receivedFps:received/elapsed,encodedFps:encoded/elapsed,droppedFrames:dropped,bitrateMbps:bytes*8/elapsed/1e6,queueSize,bufferedBytes,targetFps,pressureDrops:blocked});
    received=encoded=dropped=bytes=eligible=blocked=0;previousTime=now;
}
function handleEncodedChunk(chunk){
    if(!running)return;
    if(!transport.sendChunk(chunk,config.width,config.height)){reportError('Transport disconnected or overloaded');stopCapture();return;}
    encoded++;bytes+=chunk.byteLength;
}
async function initializeEncoder(frame,quality){
    config=await createEncoderConfig(frame.displayWidth,frame.displayHeight,quality);
    if(!running)return;
    targetFps=config.framerate;
    encoder=new VideoEncoder({output:handleEncodedChunk,error:error=>{reportError(error.message);stopCapture();}});
    encoder.configure(config);
    self.postMessage({type:'initialized',config});
}
function processFrame(frame){
    if(paused)return;
    if(encoder?.state!=='configured')return;
    const timestamp=frame.timestamp,interval=1e6/targetFps;
    if(nextTimestamp===null)nextTimestamp=timestamp;
    if(timestamp+1000<nextTimestamp){dropped++;return;}
    eligible++;
    if(encoder.encodeQueueSize>=EncoderDefaults.maxEncodeQueueSize||!transport.canEncode){blocked++;dropped++;return;}
    const keyFrame=timestamp-lastKey>=EncoderDefaults.keyFrameInterval*1000;
    encoder.encode(frame,{keyFrame});
    nextTimestamp+=(Math.max(1,Math.floor((timestamp-nextTimestamp)/interval)+1))*interval;
    if(keyFrame)lastKey=timestamp;
}
async function startCapture(readable,token,quality){
    if(started)return;started=true;running=true;
    try{
        if(typeof VideoEncoder==='undefined'||!readable)throw new Error('WebCodecs or stream unavailable');
        reader=readable.getReader();transport=new BrowserTransport();
        transport.onControl = command => {
            if (!running) return;
            if(command==='PIN_ADDED'||command==='PIN_REJECTED'){self.postMessage({type:'pinResult',ok:command==='PIN_ADDED'});return;}
            const next = command === 'PAUSE';
            if (next === paused) return;
            paused = next;
            nextTimestamp = null;
            lastKey = -Infinity;
            healthy = eligible = blocked = 0;
            console.log('[BrowserCapture]', command);
        };
        transport.onDisconnected = () => { if(running){reportError('Desktop disconnected');stopCapture();} };
        await transport.connect(token);
        if(!running)return;
        self.postMessage({type:'connected'});previousTime=performance.now();timer=setInterval(reportStatistics,5000);
        while(running){
            const {value:frame,done}=await reader.read();if(done)break;if(!frame)continue;
            try{if(!running)break;if(!transport.isReady)throw new Error('Desktop disconnected');received++;if(!encoder)await initializeEncoder(frame,quality);if(running)processFrame(frame);}finally{frame.close();}
        }
    }catch(error){if(running)reportError(error.message);}
    finally{running=false;clearInterval(timer);try{if(encoder&&encoder.state!=='closed')encoder.close();}catch{}transport?.close();if(reader){try{await reader.cancel();}catch{}try{reader.releaseLock();}catch{}}self.postMessage({type:'stopped'});}
}
self.onmessage=({data:m})=>{if(m.type==='start')startCapture(m.readable,m.token,m.quality);else if(m.type==='addPin'){if(!running||!transport?.addPin(m.region))self.postMessage({type:'pinResult',ok:false});}else if(m.type==='stop')stopCapture();};
