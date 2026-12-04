let creating;
async function ensureOffscreen(){
 if(creating)return creating;
 creating=(async()=>{const url=chrome.runtime.getURL('offscreen.html');if(!(await chrome.runtime.getContexts({contextTypes:['OFFSCREEN_DOCUMENT'],documentUrls:[url]})).length)await chrome.offscreen.createDocument({url:'offscreen.html',reasons:['USER_MEDIA'],justification:'Maintain user-selected tab capture while floating pins are active'});})();
 try{await creating;}finally{creating=null;}
}
chrome.action.onClicked.addListener(async tab=>{try{if(!tab.id)return;await ensureOffscreen();let r=await chrome.runtime.sendMessage({target:'offscreen',action:'find',tabId:tab.id});let id=r?.id;if(!id){const streamId=await chrome.tabCapture.getMediaStreamId({targetTabId:tab.id});id=crypto.randomUUID();r=await chrome.runtime.sendMessage({target:'offscreen',action:'create',id,streamId,tabId:tab.id});if(!r?.ok)throw Error(r?.error||'Capture failed');}await chrome.windows.create({url:'preview.html?'+new URLSearchParams({id,title:tab.title||''}),type:'popup',width:850,height:600,focused:true});}catch(e){console.error('[ScreenPin]',e);}});
