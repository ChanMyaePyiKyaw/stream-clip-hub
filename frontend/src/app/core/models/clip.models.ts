export type StreamPlatform = 'YouTube' | 'Facebook';

export type TriggerSource =
  | 'ManualUpload'
  | 'Hotkey'
  | 'ModButton'
  | 'VoiceKeyword'
  | 'ChatSpike'
  | 'AudioPeak';

export type ClipStatus =
  | 'New'
  | 'Claimed'
  | 'Editing'
  | 'PendingReview'
  | 'ChangesRequested'
  | 'Approved'
  | 'Skipped';

export interface ChannelDto {
  id: string;
  channelName: string;
  platform: StreamPlatform;
  externalChannelId?: string | null;
  companionKey: string;
  createdAt: string;
  isCompanionOnline: boolean;
  obsConnected: boolean;
}

export interface CompanionStatusDto {
  companionKey: string;
  isOnline: boolean;
  obsConnected: boolean;
  connectionCount: number;
}

export interface ClipsChangedEvent {
  clipId: string;
  reason: string;
}

export interface TriggerClipEvent {
  clipId: string;
  sessionId: string;
  companionKey: string;
  title: string;
  offsetSeconds: number;
  source: TriggerSource;
}

export interface SessionDto {
  id: string;
  channelId: string;
  title: string;
  platformVideoUrl?: string | null;
  isLive: boolean;
  startedAt: string;
}

export interface ReviewCommentDto {
  id: string;
  authorName: string;
  videoTimestampSeconds: number;
  body: string;
  createdAt: string;
}

export interface AiReviewCheckDto {
  safeZoneStatus: 'Pass' | 'Warn' | 'Check' | string;
  safeZoneNote: string;
  hookStrength: 'Strong' | 'Moderate' | 'NeedsBoost' | string;
  hookNote: string;
  audioClarity: 'Clear' | 'CheckLevels' | string;
  audioNote: string;
  overallNote: string;
  isDemoMode: boolean;
  modelUsed: string;
  checkedAt: string;
}

export interface VodHighlightSuggestionDto {
  startSeconds: number;
  endSeconds: number;
  timestampRange: string;
  title: string;
  reason: string;
  confidenceLabel: string;
}

export interface AnalyzeVodResponseDto {
  youTubeUrl: string;
  isDemoMode: boolean;
  modelUsed: string;
  summary: string;
  highlights: VodHighlightSuggestionDto[];
}

export interface AiStatusDto {
  geminiConfigured: boolean;
  primaryModel: string;
  fallbackModels: string[];
  enableDemoFallback: boolean;
  ffmpegAvailable: boolean;
  storageMode?: string;
  presignedUploadEnabled?: boolean;
}

export interface PresignedUploadResponseDto {
  presignedEnabled: boolean;
  storageMode: string;
  uploadUrl?: string | null;
  storageKey?: string | null;
  contentType: string;
  expiresAt?: string | null;
}

export interface ClipItemDto {
  id: string;
  streamSessionId: string;
  sessionTitle: string;
  channelName: string;
  platform: StreamPlatform;
  title: string;
  source: TriggerSource;
  status: ClipStatus;
  offsetSeconds: number;
  delaySeconds: number;
  hasRawClip: boolean;
  hasEditedClip: boolean;
  fileSizeBytes: number;
  aiTitle?: string | null;
  aiTrimStartSeconds?: number | null;
  aiTrimEndSeconds?: number | null;
  aiHookSummary?: string | null;
  hasSubtitles: boolean;
  aiCutOffWarning?: string | null;
  aiReviewCheck?: AiReviewCheckDto | null;
  aiStatus?: string | null;
  aiAnalyzedAt?: string | null;
  createdAt: string;
  comments: ReviewCommentDto[];
}
