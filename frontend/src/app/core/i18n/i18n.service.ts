import { Injectable, computed, signal } from '@angular/core';
import { ClipStatus, TriggerSource } from '../models/clip.models';
import { HubConnectionStatus } from '../services/stream-hub.service';

export type UiLang = 'my' | 'en';

const STORAGE_KEY = 'streamclip.lang';

const MESSAGES = {
  my: {
    brand: 'StreamClip Hub',
    navStreamer: 'Streamer ပင်မ',
    navEditor: 'Editor တန်းစီ',
    navMod: 'Mod အမြန်ဖြတ်',
    syncConnected: 'Live ချိတ်ဆက်ပြီး',
    syncReconnecting: 'ပြန်ချိတ်နေသည်...',
    syncDisconnected: 'ချိတ်ဆက်မှုပြတ်နေသည်',

    companionOnline: 'Companion: ချိတ်ဆက်ပြီး',
    companionOffline: 'Companion: ပိတ်ထားသည်',
    obsConnected: 'OBS: အဆင်သင့်ဖြစ်ပြီ',
    obsSimulated: 'OBS: စောင့်ဆိုင်း/Simulate',

    // Streamer Dashboard
    streamerHeader: 'Streamer စီမံခန့်ခွဲမှု',
    streamerSub: 'ချန်နယ်ချိတ်ဆက်ခြင်း၊ 60s Clip တင်ခြင်းနှင့် Editor ဖြတ်ပြီးသား Reels များ စစ်ဆေးအတည်ပြုခြင်း',
    channelsTitle: 'ချိတ်ဆက်ထားသော ချန်နယ်များ',
    noChannels: 'ချန်နယ် မရှိသေးပါ။ Companion Key ရယူရန် ချန်နယ်အသစ်တစ်ခု ထည့်ပါ။',
    companionKeyLabel: 'Companion Key',
    copy: 'ကူးယူမည်',
    copied: 'ကူးယူပြီး!',
    companionSetupBtn: '⚙️ Companion Setup',
    companionSetupHide: 'Setup ပိတ်မည်',
    companionSetupTitle: 'Streamer PC တွင် StreamClip.Companion.exe ချိတ်ဆက်နည်း',
    companionObsStepTitle: '၁။ OBS Studio ပြင်ဆင်ခြင်း',
    companionObsStep1: 'Tools → WebSocket Server Settings → Enable WebSocket Server ကို ဖွင့်ပါ (Port: 4455)။ Password ထည့်ထားပါက Show Connect Info မှ Password ယူထားပါ။',
    companionObsStep2: 'Settings → Output → Replay Buffer → Enable Replay Buffer ကို ဖွင့်ပြီး Maximum Replay Time ကို 120s – 180s ထားပါ။',
    companionObsStep3: 'Live မလွှင့်မီ OBS Main screen ညာဘက် Controls ထဲမှ Start Replay Buffer ကို နှိပ်ထားပါ။',
    companionConfigStepTitle: '၂။ appsettings.json ထည့်သွင်းခြင်း',
    companionConfigHint: 'အောက်ပါ appsettings.json ကို ဒေါင်းလုဒ်ဆွဲပြီး StreamClip.Companion.exe နှင့် ဖိုင်တွဲတစ်ခုတည်း (Folder တစ်ခုတည်း) တွင် ထားပါ (OBS Password ရှိပါက ObsPassword နေရာတွင် ဖြည့်ပါ)။',
    downloadConfigBtn: '⬇️ appsettings.json ဒေါင်းမည်',
    copyConfigBtn: 'JSON ကူးယူမည်',
    companionRunStepTitle: '၃။ StreamClip.Companion.exe ဖွင့်ခြင်း',
    companionRunNormal: 'StreamClip.Companion.exe ကို Double-click နှိပ်ဖွင့်ပါ — အပေါ်တွင် Companion: ချိတ်ဆက်ပြီး နှင့် OBS: အဆင်သင့်ဖြစ်ပြီ စိမ်းသွားပါမည်။',
    companionRunSimLabel: 'OBS မပါဘဲ စမ်းသပ်ရန် (--simulate):',
    addChannelToggle: '+ ချန်နယ်အသစ်ထည့်မည်',
    hideForm: 'ပိတ်မည်',
    channelNamePlaceholder: 'ချန်နယ်အမည် (ဥပမာ - MLBB Pro Live)',
    createChannelBtn: 'ချန်နယ်သိမ်းမည်',

    uploadCardTitle: '60s OBS Replay Clip ကိုယ်တိုင်တင်ရန်',
    uploadCardSub: 'OBS Replay Buffer ဖြင့် သိမ်းထားသော ဗီဒီယိုကို Editor ထံ ပို့ရန် ဤနေရာတွင် တင်ပါ။',
    selectSessionLabel: 'Live Session ရွေးရန်',
    clipTitlePlaceholder: 'Clip ခေါင်းစဉ် (ဥပမာ - 1v4 Savage Clutch)',
    uploadRawBtn: 'Raw Clip တင်မည်',
    uploadingRaw: 'တင်နေပါသည်...',
    uploadingPercent: 'တင်နေပါသည်... {pct}%',
    finalizingUpload: 'AI စစ်ဆေးပြီး သိမ်းဆည်းနေသည်...',
    storageModeR2: 'သိုလှောင်မှု: Cloudflare R2 (Direct)',
    storageModeLocal: 'သိုလှောင်မှု: Local Disk',
    uploadSuccess: 'တင်ပြီးပါပြီ! Editor တန်းစီစာရင်းထဲ ရောက်သွားပါပြီ။',
    uploadFailed: 'တင်မရပါ။ ဖိုင်အရွယ်အစား (.mp4/.mov/.mkv/.webm) နှင့် API ကို စစ်ဆေးပါ။',

    reviewQueueTitle: 'Clip များ စစ်ဆေးအတည်ပြုရန်',
    refresh: 'ပြန်စစ်မည်',
    filterAll: 'အားလုံး',
    filterPendingReview: 'စစ်ဆေးရန်',
    filterChangesRequested: 'ပြန်ပြင်ခိုင်း',
    filterApproved: 'အတည်ပြုပြီး',
    filterWaitingEdit: 'Edit စောင့်ဆိုင်း',
    rawClipTitle: 'မူရင်း Clip (OBS)',
    editedClipTitle: 'Edit ပြီးသား 9:16 Reel',
    waitingRawClip: 'Timestamp မှတ်ထားပြီးပါပြီ (OBS Companion သို့မဟုတ် ကိုယ်တိုင်ဖိုင်တင်ရန် စောင့်နေသည်)။',
    attachRawBtn: 'မူရင်းဖိုင်တွဲမည်',
    attaching: 'တွဲနေသည်...',
    waitingEditedClip: 'Editor ဘက်မှ 9:16 Edit ဖိုင်တင်ပေးရန် စောင့်နေပါသည်။',
    approveBtn: 'အတည်ပြုမည် (Approve)',
    requestChangesBtn: 'ပြန်ပြင်ခိုင်းမည်',
    reviewNotesTitle: 'အချိန်အတိအကျ မှတ်ချက်များ',
    useVideoTime: 'ဗီဒီယိုအချိန်ယူ',
    secondsPlaceholder: 'စက္ကန့်',
    notePlaceholder: 'ပြင်စေချင်သည့်အချက် ရေးပါ (ဥပမာ - 0:12 မှာ စာတန်းကြီးပေးပါ)',
    addNoteBtn: 'မှတ်ချက်ထည့်မည်',
    noClipsStreamer: 'Clip မရှိသေးပါ။ ဖိုင်တင်ပါ သို့မဟုတ် Mod စာမျက်နှာမှ Highlight မှတ်ပါ။',

    // Editor Dashboard
    editorTitle: 'Editor လုပ်ငန်းတန်းစီ (Clip Queue)',
    editorSub: 'Streamer မှတ်ထားသော 60s Highlight များကို Download ဆွဲပြီး 9:16 Reel အဖြစ် ပြန်တင်ပါ။',
    editorStep1: '၁။ မူရင်း Clip ကြည့်/Download ဆွဲရန်',
    editorStep2: '၂။ 9:16 Edit ပြီး ပြန်တင်ရန်',
    downloadRawBtn: 'မူရင်း Clip ဒေါင်းမည်',
    startEditingBtn: 'စတင် Edit မည်',
    editingInProgress: 'Edit လုပ်နေဆဲ',
    submitReviewBtn: 'စစ်ဆေးရန်တင်မည်',
    uploading: 'တင်နေသည်...',
    waitingForRawOnly: 'Timestamp သာ မှတ်ထားသေးသည် (Offset: {sec}s)။ မူရင်းဗီဒီယို တက်လာရန် စောင့်နေပါသည်။',
    streamerFeedback: 'Streamer မှတ်ချက်များ:',
    noClipsEditor: 'ရွေးထားသော အခြေအနေတွင် Clip မရှိသေးပါ။',

    // Mod Remote
    modTitle: 'Moderator အမြန် Highlight ဖြတ်စက်',
    modSub: 'Live ကြည့်နေစဉ် ကောင်းခန်းရောက်တိုင်း တစ်ချက်နှိပ်ရုံဖြင့် OBS Replay Buffer ကို ဖြတ်သိမ်းပေးပါမည်။',
    quickPresetsLabel: 'အမြန်ခေါင်းစဉ် ရွေးရန် (နှိပ်ရုံဖြင့် ဖြည့်ပေးမည်)',
    noteLabel: 'Clip ခေါင်းစဉ် / မှတ်ချက် (မထည့်လည်းရ)',
    noteInputPlaceholder: 'ဥပမာ - Savage ဖြစ်သွားတဲ့အခန်း',
    elapsedLabel: 'Live ကြာချိန် စက္ကန့် (မထည့်လည်းရ)',
    markBtn: 'HIGHLIGHT ဖြတ်မည်',
    markingBtn: 'မှတ်သားနေသည်...',
    markSuccess: '"{title}" ကို မှတ်သားပြီး OBS Companion ထံ ပို့လိုက်ပါပြီ!',
    markFailed: 'မှတ်သားမရပါ။ Companion Key နှင့် Backend API ကို စစ်ဆေးပါ။',
    recentMarksTitle: 'မကြာသေးမီက မှတ်ထားသော Highlight များ',
    noRecentMarks: 'Highlight မှတ်တမ်း မရှိသေးပါ။',
    captureDelayLabel: 'Zero-Miss နောက်ဆက်တွဲ စောင့်ဆိုင်းချိန် (Post-Trigger Delay)',
    captureDelayHint: 'Reaction အဆုံးထိ မပြတ်စေရန် 10s/15s ရွေးပါ (OBS Replay Buffer 120s–180s ထားရန် အကြံပြုပါသည်)',
    delayBadge: 'Delay {sec}s',

    // Gemini AI & VOD Finder
    aiSectionTitle: 'Gemini AI အကြံပြုချက်',
    aiBadgeDemo: 'AI Demo',
    aiBadgeLive: 'Gemini AI',
    aiSuggestedTitle: 'AI ခေါင်းစဉ်',
    aiBestTrim: 'အကောင်းဆုံးဖြတ်ရန်',
    aiSocialCaption: 'Social Caption & Hashtags',
    aiAnalyzeBtn: 'Gemini AI ဖြင့် စစ်မည်',
    aiReanalyzeBtn: 'AI ပြန်စစ်မည်',
    aiAnalyzing: 'AI စစ်ဆေးနေသည်...',
    downloadSrtBtn: '.srt စာတန်းဖိုင် ဒေါင်းမည်',
    aiPreCheckTitle: 'AI 9:16 အကြိုစစ်ဆေးချက် (Pre-Review)',
    aiRunPreCheckBtn: '9:16 Pre-Check စစ်မည်',
    aiSafeZone: 'Safe-Zone',
    aiHookStrength: 'Hook အား',
    aiAudioClarity: 'အသံ',
    vodFinderTitle: 'YouTube VOD Highlight ရှာဖွေစက် (Gemini AI)',
    vodFinderSub: 'Public YouTube Live/VOD Link ထည့်ပါ — Gemini AI က ကောင်းခန်း Timestamp များ ရှာပေးပြီး ၁ ချက်တည်း Clip မှတ်ပေးပါမည်။',
    vodUrlPlaceholder: 'https://www.youtube.com/watch?v=...',
    vodFromMinPlaceholder: 'စမည့် မိနစ် (ဥပမာ 75)',
    vodToMinPlaceholder: 'ဆုံးမည့် မိနစ် (ဥပမာ 100)',
    vodAiReady: 'Gemini Key: ချိတ်ဆက်ပြီး',
    vodAiNotSet: 'Gemini Key: Demo Mode',
    vodAnalyzeBtn: 'Highlight ရှာမည်',
    vodAnalyzing: 'VOD စစ်ဆေးနေသည်...',
    vodCreateClipBtn: '+ Clip မှတ်မည်',
    vodCreatedClip: 'မှတ်ပြီး!',
    vodErrorInvalid: 'YouTube URL မှန်ကန်ကြောင်း စစ်ဆေးပါ (youtube.com သို့မဟုတ် youtu.be)။',
    openVodFinderLink: 'YouTube VOD မှ Highlight ရှာရန် →',

    // Quick Guide Modal
    guideBtnLabel: 'အသုံးပြုပုံ',
    guideCloseBtn: 'ပိတ်မည်',
    guideTitle: 'StreamClip Hub — စနစ်အကျဉ်းချုပ်နှင့် အသုံးပြုပုံ အဆင့်ဆင့်',
    guideSubtitle: 'Live Stream ကောင်းခန်းများကို မလွတ်တမ်း ဖြတ်ယူပြီး AI အကူအညီဖြင့် 9:16 TikTok / Reels / Shorts အဖြစ် အမြန်ဆုံး ထုတ်လုပ်ပေးသည့် စနစ်ဖြစ်ပါသည်။',
    guideFlowLabel: 'Live / VOD → Highlight မှတ် → OBS အလိုအလျောက်သိမ်း → Gemini AI Title & .srt → Editor 9:16 → Streamer Approve',
    guideHighlightsTitle: 'အဓိက လုပ်ဆောင်ချက် အကျဉ်းချုပ်',
    guideFeat1Title: 'Zero-Miss Highlight Capture',
    guideFeat1Desc: 'Mod ခလုတ်နှိပ်ပြီး 10s/15s စောင့်ပြီးမှ ဖြတ်ပေးသဖြင့် Reaction အဆုံးထိ မပြတ်ပါ (OBS Replay Buffer 120s–180s ထားရန် အကြံပြုသည်)။ OBS Recording ဖွင့်ထားပါက FFmpeg ဖြင့် အတိအကျ ဖြတ်ယူနိုင်သည်။',
    guideFeat2Title: 'Gemini AI Raw Analysis & .srt',
    guideFeat2Desc: 'Raw Clip တက်လာသည်နှင့် မြန်မာ/အင်္ဂလိပ် Title၊ အကောင်းဆုံးဖြတ်ရန် Trim Window၊ Social Caption + Hashtags နှင့် .srt စာတန်းဖိုင်ကို အလိုအလျောက် ထုတ်ပေးသည်။',
    guideFeat3Title: '9:16 AI Pre-Check & YouTube VOD Finder',
    guideFeat3Desc: 'Edit ပြီးသား 9:16 Reel ကို Safe-Zone/Hook/Audio အကြိုစစ်ပေးပြီး Public YouTube VOD Link ထည့်ရုံဖြင့် Highlight Timestamp များ ရှာပေးနိုင်သည်။',
    guideStepsTitle: 'စတင်အသုံးပြုပုံ အဆင့်ဆင့် (Step-by-Step)',
    guideStep1Title: 'အဆင့် ၁ — Streamer Setup & OBS Companion ချိတ်ဆက်ခြင်း',
    guideStep1Body: 'Streamer ပင်မ စာမျက်နှာတွင် ချန်နယ်မှ ⚙️ Companion Setup ကိုနှိပ်ပြီး appsettings.json ဒေါင်းလုဒ်ဆွဲပါ။ Streamer PC တွင် OBS WebSocket (Port 4455) + Start Replay Buffer (120–180s) ဖွင့်ပြီး StreamClip.Companion.exe ကို Run ထားပါ (စမ်းသပ်ရန် --simulate သုံးနိုင်သည်)။',
    guideStep2Title: 'အဆင့် ၂ — Live ကြည့်နေစဉ် Highlight မှတ်ခြင်း (Mod / Streamer)',
    guideStep2Body: 'Mod အမြန်ဖြတ် စာမျက်နှာတွင် Post-Trigger Delay (10s သို့မဟုတ် 15s) ရွေးပြီး ကောင်းခန်းရောက်တိုင်း HIGHLIGHT ဖြတ်မည် ကို နှိပ်ပါ။ Live ပြီးသွားသော YouTube VOD ဖြစ်ပါက Streamer စာမျက်နှာရှိ VOD Finder တွင် Link ထည့်၍ ၁ ချက်တည်း Clip မှတ်နိုင်သည်။',
    guideStep3Title: 'အဆင့် ၃ — Editor မှ AI အကူအညီဖြင့် 9:16 Reel ဖြတ်တင်ခြင်း',
    guideStep3Body: 'Editor တန်းစီ စာမျက်နှာတွင် Gemini AI အကြံပြုထားသော Best Trim အချိန်၊ Title နှင့် .srt စာတန်းဖိုင်ကို ကြည့်၍ Raw Clip ဒေါင်းယူပါ။ 9:16 အဖြစ် Edit ပြီး ပြန်တင်ပါက AI 9:16 Pre-Check ကို အလိုအလျောက် စစ်ပေးပါမည်။',
    guideStep4Title: 'အဆင့် ၄ — Streamer စစ်ဆေးအတည်ပြုခြင်း',
    guideStep4Body: 'Streamer ပင်မ စာမျက်နှာတွင် Editor တင်ထားသော 9:16 Reel နှင့် AI Pre-Check မှတ်ချက်များကို ကြည့်ရှုပါ။ ပြင်စရာရှိပါက ဗီဒီယိုအချိန်အတိအကျဖြင့် မှတ်ချက်ရေး၍ ပြန်ပြင်ခိုင်းနိုင်ပြီး အဆင်ပြေပါက Approve နှိပ်နိုင်ပါသည်။',
    guideGoStreamer: 'Streamer ပင်မသို့',
    guideGoMod: 'Mod အမြန်ဖြတ်သို့',
    guideGoEditor: 'Editor တန်းစီသို့',
  },
  en: {
    brand: 'StreamClip Hub',
    navStreamer: 'Streamer Portal',
    navEditor: 'Editor Queue',
    navMod: 'Mod Remote',
    syncConnected: 'Live Sync: Connected',
    syncReconnecting: 'Live Sync: Reconnecting...',
    syncDisconnected: 'Live Sync: Offline',

    companionOnline: 'Companion: Online',
    companionOffline: 'Companion: Offline',
    obsConnected: 'OBS: Connected',
    obsSimulated: 'OBS: Waiting / Simulated',

    // Streamer Dashboard
    streamerHeader: 'Streamer Workspace',
    streamerSub: 'Manage channels, upload 60s OBS clips, and review finished 9:16 edits with timestamped notes.',
    channelsTitle: 'Your Stream Channels',
    noChannels: 'No channels yet. Add one to generate your Companion Key.',
    companionKeyLabel: 'Companion Key',
    copy: 'Copy',
    copied: 'Copied!',
    companionSetupBtn: '⚙️ Companion Setup',
    companionSetupHide: 'Hide Setup',
    companionSetupTitle: 'How to Connect StreamClip.Companion.exe on Streamer PC',
    companionObsStepTitle: '1. Configure OBS Studio',
    companionObsStep1: 'Open Tools → WebSocket Server Settings → check Enable WebSocket Server (Port: 4455). Note the password if authentication is enabled.',
    companionObsStep2: 'Open Settings → Output → Replay Buffer → check Enable Replay Buffer and set Maximum Replay Time to 120s – 180s.',
    companionObsStep3: 'Before going live, click Start Replay Buffer in the OBS Controls dock.',
    companionConfigStepTitle: '2. Place appsettings.json Next to the .exe',
    companionConfigHint: 'Download this pre-filled appsettings.json and place it in the same folder as StreamClip.Companion.exe (add ObsPassword if you enabled OBS auth).',
    downloadConfigBtn: '⬇️ Download appsettings.json',
    copyConfigBtn: 'Copy JSON',
    companionRunStepTitle: '3. Run StreamClip.Companion.exe',
    companionRunNormal: 'Double-click StreamClip.Companion.exe — the badges above will turn green (Companion: Online and OBS: Connected).',
    companionRunSimLabel: 'Test without OBS (--simulate):',
    addChannelToggle: '+ Add Channel',
    hideForm: 'Close',
    channelNamePlaceholder: 'Channel Name (e.g. MLBB Pro Live)',
    createChannelBtn: 'Save Channel',

    uploadCardTitle: 'Upload 60s OBS Replay Clip',
    uploadCardSub: 'Save a 60s clip via OBS Replay Buffer and upload it here for your editor.',
    selectSessionLabel: 'Stream Session',
    clipTitlePlaceholder: 'Clip title (e.g. 1v4 Savage Clutch)',
    uploadRawBtn: 'Upload Raw Clip',
    uploadingRaw: 'Uploading...',
    uploadingPercent: 'Uploading... {pct}%',
    finalizingUpload: 'Finalizing & analyzing...',
    storageModeR2: 'Storage: Cloudflare R2 (Direct)',
    storageModeLocal: 'Storage: Local Disk',
    uploadSuccess: 'Uploaded! Your editor can now preview and download it.',
    uploadFailed: 'Upload failed. Verify file format (.mp4/.mov/.mkv/.webm) and API status.',

    reviewQueueTitle: 'Clips & Streamer Review',
    refresh: 'Refresh',
    filterAll: 'All',
    filterPendingReview: 'Needs Review',
    filterChangesRequested: 'Changes Requested',
    filterApproved: 'Approved',
    filterWaitingEdit: 'In Progress',
    rawClipTitle: 'Raw Clip (OBS)',
    editedClipTitle: 'Edited 9:16 Reel',
    waitingRawClip: 'Timestamp marked (waiting for OBS companion or manual attach).',
    attachRawBtn: 'Attach Raw Clip',
    attaching: 'Attaching...',
    waitingEditedClip: 'Waiting for editor to upload final 9:16 edit.',
    approveBtn: 'Approve',
    requestChangesBtn: 'Request Changes',
    reviewNotesTitle: 'Timestamped Review Notes',
    useVideoTime: 'Use video time',
    secondsPlaceholder: 'Sec',
    notePlaceholder: 'Add review feedback (e.g. Make subtitle bigger at 0:12)',
    addNoteBtn: 'Add Note',
    noClipsStreamer: 'No clips yet. Upload a clip or mark a highlight from Mod Remote.',

    // Editor Dashboard
    editorTitle: 'Editor Clip Queue',
    editorSub: 'Preview 60s highlights, download raw clips, and upload finished 9:16 vertical reels.',
    editorStep1: '1. Preview / Download Raw Clip',
    editorStep2: '2. Upload Finished 9:16 Edit',
    downloadRawBtn: 'Download Raw Clip',
    startEditingBtn: 'Start Editing',
    editingInProgress: 'Editing',
    submitReviewBtn: 'Submit for Review',
    uploading: 'Uploading...',
    waitingForRawOnly: 'Timestamp marker only (Offset: {sec}s). Waiting for raw clip upload.',
    streamerFeedback: 'Streamer Feedback:',
    noClipsEditor: 'No clips match this filter.',

    // Mod Remote
    modTitle: 'Moderator Quick-Clip Remote',
    modSub: 'Tap once during the stream to mark a highlight timestamp and trigger OBS Replay Buffer.',
    quickPresetsLabel: 'Quick Label Presets',
    noteLabel: 'Quick Note / Label (optional)',
    noteInputPlaceholder: 'e.g. Funny fail / Savage moment',
    elapsedLabel: 'Stream Elapsed Seconds (optional)',
    markBtn: 'MARK HIGHLIGHT CLIP',
    markingBtn: 'Marking...',
    markSuccess: 'Marked "{title}" and sent TriggerClip via SignalR!',
    markFailed: 'Failed to mark clip. Verify Companion Key and backend API.',
    recentMarksTitle: 'Recent Marked Highlights',
    noRecentMarks: 'No marked highlights yet.',
    captureDelayLabel: 'Zero-Miss Post-Trigger Delay',
    captureDelayHint: 'Wait 10s/15s before saving so reactions aren\'t cut off (recommend 120s–180s OBS Replay Buffer).',
    delayBadge: 'Delay {sec}s',

    // Gemini AI & VOD Finder
    aiSectionTitle: 'Gemini AI Insights',
    aiBadgeDemo: 'AI Demo',
    aiBadgeLive: 'Gemini AI',
    aiSuggestedTitle: 'AI Title',
    aiBestTrim: 'Best Trim',
    aiSocialCaption: 'Social Caption & Hashtags',
    aiAnalyzeBtn: 'Analyze with Gemini AI',
    aiReanalyzeBtn: 'Re-analyze',
    aiAnalyzing: 'Analyzing...',
    downloadSrtBtn: 'Download .srt Subtitles',
    aiPreCheckTitle: 'AI 9:16 Pre-Review Check',
    aiRunPreCheckBtn: 'Run 9:16 Pre-Check',
    aiSafeZone: 'Safe-Zone',
    aiHookStrength: 'Hook',
    aiAudioClarity: 'Audio',
    vodFinderTitle: 'YouTube VOD Highlight Finder (Gemini AI)',
    vodFinderSub: 'Paste a public YouTube VOD URL to discover highlight timestamps and create clip marks in 1 click.',
    vodUrlPlaceholder: 'https://www.youtube.com/watch?v=...',
    vodFromMinPlaceholder: 'From min (opt.)',
    vodToMinPlaceholder: 'To min (opt.)',
    vodAiReady: 'Gemini Key: Connected',
    vodAiNotSet: 'Gemini Key: Demo Mode',
    vodAnalyzeBtn: 'Find Highlights',
    vodAnalyzing: 'Scanning VOD...',
    vodCreateClipBtn: '+ Mark Clip',
    vodCreatedClip: 'Marked!',
    vodErrorInvalid: 'Enter a valid public YouTube URL (youtube.com or youtu.be).',
    openVodFinderLink: 'Scan YouTube VOD for Highlights →',

    // Quick Guide Modal
    guideBtnLabel: 'Quick Guide',
    guideCloseBtn: 'Close',
    guideTitle: 'StreamClip Hub — System Overview & Step-by-Step Guide',
    guideSubtitle: 'Capture live stream highlights without missing endings and turn them into 9:16 TikTok / Reels / Shorts faster with Gemini AI.',
    guideFlowLabel: 'Live / VOD → Mark Highlight → OBS Auto-Capture → Gemini AI Title & .srt → Editor 9:16 → Streamer Approve',
    guideHighlightsTitle: 'Core Capabilities',
    guideFeat1Title: 'Zero-Miss Highlight Capture',
    guideFeat1Desc: 'Waits a configurable 10s/15s post-trigger delay before saving so ending reactions aren\'t cut off (120s–180s OBS Replay Buffer recommended), with optional FFmpeg active-recording slicing.',
    guideFeat2Title: 'Gemini AI Raw Analysis & .srt',
    guideFeat2Desc: 'Automatically generates catchy Burmese/English titles, best trim windows, social captions + hashtags, cut-off warnings, and downloadable .srt subtitle files.',
    guideFeat3Title: '9:16 AI Pre-Check & YouTube VOD Finder',
    guideFeat3Desc: 'Checks edited 9:16 reels for Safe-Zone, opening hook, and audio clarity, and scans public YouTube VOD URLs to create clip marks in 1 click.',
    guideStepsTitle: 'How to Start (Step-by-Step)',
    guideStep1Title: 'Step 1 — Streamer Setup & Connect OBS Companion',
    guideStep1Body: 'In Streamer Portal, click ⚙️ Companion Setup on your channel to download a pre-filled appsettings.json. On your streaming PC, enable OBS WebSocket (Port 4455) + Start Replay Buffer (120–180s), then run StreamClip.Companion.exe (or use --simulate for testing).',
    guideStep2Title: 'Step 2 — Mark Highlights Live (or Scan a YouTube VOD)',
    guideStep2Body: 'In Mod Remote, pick a 10s or 15s delay and tap MARK HIGHLIGHT CLIP whenever an epic moment happens. For past streams, paste a public YouTube VOD URL in Streamer Portal to mark highlights in 1 click.',
    guideStep3Title: 'Step 3 — Edit 9:16 Reels Faster in Editor Queue',
    guideStep3Body: 'In Editor Queue, check Gemini AI\'s Best Trim window, Title, Caption, and download the Raw Clip + .srt subtitles. Upload your finished 9:16 edit and AI will run a Safe-Zone / Hook / Audio pre-check.',
    guideStep4Title: 'Step 4 — Streamer Review & Approval',
    guideStep4Body: 'In Streamer Portal, preview the 9:16 edit alongside the AI pre-check notes. Add timestamped feedback to request changes or click Approve when ready to publish.',
    guideGoStreamer: 'Go to Streamer Portal',
    guideGoMod: 'Go to Mod Remote',
    guideGoEditor: 'Go to Editor Queue',
  },
} as const;

export type TranslationKey = keyof (typeof MESSAGES)['en'];

@Injectable({ providedIn: 'root' })
export class I18nService {
  readonly lang = signal<UiLang>(this.loadInitialLang());
  readonly t = computed(() => MESSAGES[this.lang()]);

  setLang(next: UiLang): void {
    this.lang.set(next);
    try {
      globalThis.localStorage?.setItem(STORAGE_KEY, next);
    } catch {
      // Ignore storage failures in restricted contexts.
    }
  }

  statusLabel(status: ClipStatus): string {
    const isMy = this.lang() === 'my';
    switch (status) {
      case 'New':
        return isMy ? 'အသစ် (New)' : 'New';
      case 'Claimed':
        return isMy ? 'လက်ခံပြီး' : 'Claimed';
      case 'Editing':
        return isMy ? 'Edit နေဆဲ' : 'Editing';
      case 'PendingReview':
        return isMy ? 'စစ်ဆေးရန်' : 'Pending Review';
      case 'ChangesRequested':
        return isMy ? 'ပြန်ပြင်ခိုင်း' : 'Changes Requested';
      case 'Approved':
        return isMy ? 'အတည်ပြုပြီး' : 'Approved';
      case 'Skipped':
        return isMy ? 'ကျော်ထား' : 'Skipped';
    }
  }

  sourceLabel(source: TriggerSource): string {
    const isMy = this.lang() === 'my';
    switch (source) {
      case 'ModButton':
        return isMy ? 'Mod ခလုတ်' : 'Mod Button';
      case 'Hotkey':
        return isMy ? 'Hotkey' : 'Hotkey';
      case 'ManualUpload':
        return isMy ? 'ကိုယ်တိုင်တင်' : 'Manual Upload';
      case 'VoiceKeyword':
        return isMy ? 'အသံ' : 'Voice';
      case 'ChatSpike':
        return isMy ? 'Chat Peak' : 'Chat Spike';
      case 'AudioPeak':
        return isMy ? 'Audio Peak' : 'Audio Peak';
    }
  }

  syncLabel(state: HubConnectionStatus): string {
    const m = this.t();
    if (state === 'connected') return m.syncConnected;
    if (state === 'reconnecting') return m.syncReconnecting;
    return m.syncDisconnected;
  }

  private loadInitialLang(): UiLang {
    try {
      const saved = globalThis.localStorage?.getItem(STORAGE_KEY);
      if (saved === 'en' || saved === 'my') {
        return saved;
      }
    } catch {
      // Ignore storage access issues.
    }
    return 'my';
  }
}
