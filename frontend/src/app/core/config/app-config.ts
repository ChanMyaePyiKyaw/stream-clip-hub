interface StreamClipRuntimeConfig {
  apiBaseUrl?: string;
}

export function getApiOrigin(): string {
  const globalObj = globalThis as { __STREAMCLIP_CONFIG__?: StreamClipRuntimeConfig };
  const raw = globalObj.__STREAMCLIP_CONFIG__?.apiBaseUrl ?? '';
  return raw.trim().replace(/\/+$/, '');
}
