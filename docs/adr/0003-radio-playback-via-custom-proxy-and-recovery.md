# ADR 0003: Radio playback through the on-speaker `/custom/v1/playback` proxy + Fix-button recovery

- **Status:** Accepted
- **Date:** 2026-05-29
- **Supersedes:** [ADR 0002](0002-radio-browser-playback-preflight.md) (which assumed direct-URL playback was viable)

## Context

ADR 0001 + 0002 added preflights that catch incompatible streams *before* `/select`, plus a `WaitForPlaybackOutcomeAsync` post-monitor that detects when the speaker silently drifts into `INVALID_SOURCE`. Those are still useful, but they didn't address the underlying reason BBC Afrique, NPO Radio 1 and most other RadioBrowser stations failed: the `/select` payload itself was wrong for this speaker.

Empirical findings against the live speaker (192.168.178.31:8090):

1. **`source="URL"` is not a valid source on the SoundTouch.** `/sources` advertises `BLUETOOTH`, `NOTIFICATION`, `ALEXA`, `TUNEIN`, `LOCAL_INTERNET_RADIO`, `RADIO_BROWSER`. Any `/select` with `source="URL"` returns `error 1005 UNKNOWN_SOURCE_ERROR` and the speaker enters `INVALID_SOURCE`. The previous commit (which switched MAUI from `LOCAL_INTERNET_RADIO` to `URL`) was a regression.
2. **`LOCAL_INTERNET_RADIO` only accepts URLs that route through the on-speaker soundtouch-service proxy.** The Marge/BMX shim is hosted *on the speaker itself* (the user's setup), so the speaker's stored preset locations look like `http://localhost:8000/custom/v1/playback/<base64-encoded-real-stream-url>?name=…`. `soundtouch-service`'s `HandleCustomPlayback` decodes the base64 and returns a BMX custom stream response the speaker then plays. MAUI never speaks to the proxy — it just constructs the URL the speaker will dial out to from its own loopback.
3. **`soundtouch-service` uses Go's strict `base64.URLEncoding` decoder, which requires `=` padding.** Stripping the padding makes the decode fail, falls through to a literal-URL path, and the speaker ends up trying to fetch `aHR0c…` as a hostname → `INVALID_SOURCE`. The encoder in `RadioBrowserStation` had been stripping `=` to look "prettier"; this is now wrong.
4. **Once stuck in `INVALID_SOURCE`, the speaker rejects almost every `/select` payload** (`URL`, `TUNEIN`, `LOCAL_INTERNET_RADIO` with new locations, `STANDBY`) with `1005`. The only reliable recovery routes are hardware key presses (`POWER`, `PRESET_1..6`) and the few `/select` payloads the speaker treats as "switch source" (e.g. `AUX`).

## Decision

### 1. `RadioBrowserStation.PlaybackLocation` builds the on-speaker proxy URL

```
http://localhost:8000/custom/v1/playback/{url-safe-base64(streamUrl)}?name={…}&imageUrl={…}
```

- URL-safe base64 alphabet (`-`/`_`) **with** `=` padding — matches `base64.URLEncoding` on the Go side.
- The base host is hard-coded to `localhost:8000` because soundtouch-service runs on the speaker; "localhost" is the speaker's loopback. MAUI never resolves it.
- `/select` uses `source="LOCAL_INTERNET_RADIO"`, `type="stationurl"`.

### 2. The RadioBrowser-specific preflight is removed

It served two jobs that are now obsolete or redundant:

- *Block incompatible streams.* The capability filter in `BrowseService.FilterCompatibleRadioBrowserStations` already drops HLS (`hls=1` / `.m3u8`), indirect playlists and unsupported codecs at search time before they ever reach the UI.
- *Catch the impossible.* The post-`/select` monitor (`WaitForPlaybackOutcomeAsync`) catches anything that slips through.

Two layers (filter + post-monitor) are sufficient. Three made the call site noisy without adding coverage.

### 3. New `SpeakerStateTracker` observes every `NowPlaying`

A session-singleton wired to `SoundTouchWebSocket.NowPlayingUpdated` plus explicit `Record(...)` calls from view models. It remembers the most recent non-`INVALID_SOURCE` `NowPlaying` (`STANDBY` counts as good — a valid resting state) and raises `InvalidSourceChanged` on transitions.

### 4. New `SpeakerRecovery` powers the Fix button

```
RecoverAsync() →
  1. If snapshot.IsStandby   → POWER key (restores the STANDBY state)
  2. If snapshot is valid    → /select the snapshot's ContentItem
  3. (fallback)              → PRESET_1 key
  4. (last resort)           → POWER → STANDBY
```

The chain is ordered so the user keeps as much of their previous state as possible. POWER → STANDBY is the safety net, not the default.

### 5. The Fix banner is visible on every page that watches the tracker

`MainPage` and `BrowsePage` both bind to `InvalidSourceDetected` and show a "Fix" button whenever the speaker is stuck — independent of whether the local view model just triggered a failure. This means a stale recent, a flaky upstream, or any other path that lands the speaker in `INVALID_SOURCE` always offers the user a one-tap escape from anywhere in the app.

## Consequences

### Positive

- RadioBrowser stations actually play. Verified end-to-end on a live SoundTouch with NPO Radio 1 reaching `PLAY_STATE` (testing was done at volume 1 — see [the volume-1 rule memory](../../) — to keep the household happy).
- `INVALID_SOURCE` is always recoverable in one tap, from any page.
- The Fix button restores the user's previous state when possible (no surprise STANDBY).
- MAUI stays loosely coupled: it never calls `soundtouch-service` over HTTP — only the speaker does, from its own loopback.

### Negative

- MAUI now depends on soundtouch-service being installed *on the speaker*. That dependency is implicit — there's nothing in MAUI today that probes it. If a future speaker is added without the Marge/BMX shim, every RadioBrowser play will go to `INVALID_SOURCE` and only the Fix button will save the user.
- The proxy base URL is hard-coded to `http://localhost:8000`. If soundtouch-service is ever rehosted off the speaker (e.g. onto a phone-side proxy — see follow-up below), this becomes wrong.
- HLS streams still cannot play. The capability filter drops them at the source.

## Follow-up

- Surface a one-line diagnostic when `now_playing` returns a content item whose `location` host is *not* the on-speaker proxy — that's a sign the speaker has been re-onboarded or the shim isn't running.
- If the project ever needs to support a speaker without the on-speaker shim, the proxy URL builder should become a configured `IPlaybackUrlBuilder` so an alternate (e.g. embedded MAUI proxy) can plug in.
