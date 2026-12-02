// Playgama Bridge calls for Portal.cs. The TrashTalk-Playgama template runs bridge.initialize() and sets window.TTBridge
// (and window.TTSaveData from Bridge storage) before Unity starts. Without it every call is a no-op and no ad is offered.
mergeInto(LibraryManager.library, {
  TT_Has: function () { return window.TTBridge ? 1 : 0; },

  TT_CanAd: function (kind) {
    var b = window.TTBridge;
    if (!b) return 0;
    var ad = b.advertisement;
    return (kind === 1 ? ad.isRewardedSupported : ad.isInterstitialSupported) ? 1 : 0;
  },

  // Bridge answers through state events: opened, rewarded (rewarded only), then closed or failed.
  TT_ShowAd: function (kind) {
    var b = window.TTBridge;
    var done = function (earned) { if (window.TTUnity) window.TTUnity.SendMessage('Systems', 'OnAdDone', earned ? '1' : '0'); };
    if (!b) { done(false); return; }
    var ad = b.advertisement;
    var ev = kind === 1 ? b.EVENT_NAME.REWARDED_STATE_CHANGED : b.EVENT_NAME.INTERSTITIAL_STATE_CHANGED;
    var earned = false;
    var onState = function (state) {
      if (state === 'rewarded') earned = true;
      else if (state === 'closed' || state === 'failed') {
        ad.off(ev, onState);
        try { window.focus(); } catch (e) { }
        done(earned);
      }
    };
    ad.on(ev, onState);
    try { if (kind === 1) ad.showRewarded(); else ad.showInterstitial(); }
    catch (e) { ad.off(ev, onState); done(false); }
  },

  TT_Message: function (msg) {
    if (window.TTBridge) { try { window.TTBridge.platform.sendMessage(UTF8ToString(msg)); } catch (e) { } }
  },

  TT_Save: function (data) {
    var s = UTF8ToString(data);
    if (window.TTBridge && typeof window.TTSaveData === 'string') {
      window.TTSaveData = s;
      window.TTBridge.storage.set('trashtalk', s).catch(function (e) { console.warn('[TrashTalk] save failed', e); });
    }
  },

  TT_Load: function () {
    var s = typeof window.TTSaveData === 'string' ? window.TTSaveData : '';
    var size = lengthBytesUTF8(s) + 1;
    var buf = _malloc(size);
    stringToUTF8(s, buf, size);
    return buf;
  },

  TT_Banner: function (show) {
    var b = window.TTBridge;
    if (!b || !b.advertisement.isBannerSupported) return;
    try { if (show) b.advertisement.showBanner(); else b.advertisement.hideBanner(); } catch (e) { }
  }
});
