export const EncoderDefaults = Object.freeze({ maxEncodeQueueSize: 2, keyFrameInterval: 2000 });
export const QualityProfiles = Object.freeze({
    performance: Object.freeze({ maxWidth:1280,maxHeight:720,targetFps:15,bitrate:2_000_000 }),
    balanced: Object.freeze({ maxWidth:1920,maxHeight:1080,targetFps:30,bitrate:6_000_000 }),
    high: Object.freeze({ maxWidth:2560,maxHeight:1440,targetFps:30,bitrate:12_000_000 }),
    ultra: Object.freeze({ maxWidth:2560,maxHeight:1440,targetFps:60,bitrate:20_000_000 })
});
export function calculateResolution(width,height,profile=QualityProfiles.balanced) {
    if (!(width>0 && height>0)) throw new Error('Invalid source resolution');
    const scale=Math.min(profile.maxWidth/width,profile.maxHeight/height,1);
    return {width:Math.max(2,Math.floor(width*scale/2)*2),height:Math.max(2,Math.floor(height*scale/2)*2)};
}
export async function createEncoderConfig(width,height,quality='balanced') {
    const candidates=quality==='ultra'?['ultra','high','balanced','performance']:quality==='high'?['high','balanced','performance']:quality==='performance'?['performance']:['balanced','performance'];
    for(const name of candidates) {
        const profile=QualityProfiles[name];
        const resolution=calculateResolution(width,height,profile);
        const macroblocks=Math.ceil(resolution.width/16)*Math.ceil(resolution.height/16);
        const rate=macroblocks*profile.targetFps;
        const level=rate>589824?'33':macroblocks>8704?'32':'2A';
        for(const prefix of ['6400','4D00','4200']) {
            const config={codec:`avc1.${prefix}${level}`,...resolution,bitrate:profile.bitrate,framerate:profile.targetFps,hardwareAcceleration:'prefer-hardware',latencyMode:'realtime',bitrateMode:'variable',avc:{format:'annexb'}};
            try {const result=await VideoEncoder.isConfigSupported(config);if(result.supported)return result.config;} catch(error){console.warn('[Encoder]',config.codec,error);}
        }
    }
    throw new Error('No supported H.264 encoder found');
}
