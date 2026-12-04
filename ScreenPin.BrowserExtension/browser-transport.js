const TransportConfig = Object.freeze({url:'ws://127.0.0.1:18765/capture',magic:0x314E5053,version:1,headerSize:32,maxPayloadSize:4*1024*1024,softBufferLimit:128*1024,hardBufferLimit:1024*1024,connectTimeout:5000});
export class BrowserTransport {
    constructor(){this.socket=null;this.authenticated=false;this.sequence=0;this.waitingForKeyFrame=true;this.onControl=null;this.onDisconnected=null;}
    get isReady(){return this.authenticated&&this.socket?.readyState===WebSocket.OPEN;}
    get bufferedAmount(){return this.socket?.bufferedAmount??0;}
    get canEncode(){return this.isReady&&this.bufferedAmount<TransportConfig.softBufferLimit;}
    connect(token){return new Promise((resolve,reject)=>{
        const socket=new WebSocket(TransportConfig.url);this.socket=socket;this.authenticated=false;this.sequence=0;this.waitingForKeyFrame=true;
        let settled=false;
        const fail=message=>{if(settled)return;settled=true;clearTimeout(timeout);this.close();reject(new Error(message));};
        const timeout=setTimeout(()=>fail('WebSocket connection timeout'),TransportConfig.connectTimeout);
        socket.binaryType='arraybuffer';
        socket.onopen=()=>{try{socket.send(token);}catch(error){fail(error.message);}};
        socket.onmessage=event=>{
            if(this.socket!==socket)return;
            if(!settled){if(event.data!=='OK'){fail(event.data==='AUTH_FAILED'?'Authentication failed':'Unexpected authentication response');return;}settled=true;clearTimeout(timeout);this.authenticated=true;resolve();return;}
            if(this.authenticated&&(event.data==='PAUSE'||event.data==='RESUME'||event.data==='PIN_ADDED'||event.data==='PIN_REJECTED'))this.onControl?.(event.data);
        };
        socket.onerror=()=>{if(!settled)fail('WebSocket connection failed');else if(this.socket===socket){this.close();this.onDisconnected?.();}};
        socket.onclose=()=>{if(!settled){fail('WebSocket disconnected');return;}if(this.socket===socket){this.socket=null;this.authenticated=false;this.onDisconnected?.();}};
    });}
    addPin(region){
        if(!this.isReady || this.bufferedAmount>=TransportConfig.softBufferLimit) return false;
        if(!Array.isArray(region)||region.length!==4||!region.every(v=>Number.isInteger(v)&&v>=0&&v<=10000)||region[0]>=region[2]||region[1]>=region[3]) return false;
        try{this.socket.send('ADD_PIN|'+region.join(','));return true;}catch{return false;}
    }
    sendChunk(chunk,width,height){
        if(!this.isReady)return false;
        const key=chunk.type==='key';if(this.waitingForKeyFrame&&!key)return true;
        const length=chunk.byteLength,packetLength=32+length;
        if(length<=0||length>TransportConfig.maxPayloadSize||this.bufferedAmount+packetLength>TransportConfig.hardBufferLimit){this.close();return false;}
        const packet=new ArrayBuffer(packetLength),header=new DataView(packet);
        header.setUint32(0,TransportConfig.magic,true);header.setUint8(4,TransportConfig.version);header.setUint8(5,key?1:0);header.setUint16(6,0,true);header.setUint32(8,this.sequence,true);header.setBigInt64(12,BigInt(chunk.timestamp),true);header.setUint16(20,width,true);header.setUint16(22,height,true);header.setUint32(24,length,true);header.setUint32(28,0,true);chunk.copyTo(new Uint8Array(packet,32));
        try{this.socket.send(packet);this.sequence=(this.sequence+1)>>>0;this.waitingForKeyFrame=false;return true;}catch{this.close();return false;}
    }
    close(){const socket=this.socket;this.socket=null;this.authenticated=false;this.waitingForKeyFrame=true;if(socket&&(socket.readyState===WebSocket.OPEN||socket.readyState===WebSocket.CONNECTING))socket.close();}
}
