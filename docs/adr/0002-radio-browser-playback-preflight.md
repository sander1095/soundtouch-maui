# ADR 0002: Preflight RadioBrowser playback and stream direct URLs

- **Status:** Accepted
- **Date:** 2026-05-28

## Context

Browsing and playing RadioBrowser stations from the MAUI app had two latent issues that combined to put the speaker into `INVALID_SOURCE` and surface no usable error to the user.

1. **Phantom playback location.** `RadioBrowserStation.PlaybackLocation` was built as `https://all.api.radio-browser.info/soundtouch/stations/byuuid/{uuid}`. That path does not exist on the public radio-browser.info API — it only lived in the old Go `soundtouch-service` BMX proxy. The public API responds `HTTP 404` for it. The MAUI app was sending this URL to the speaker's `/select` with `source="LOCAL_INTERNET_RADIO"`. The speaker accepted the XML, tried to fetch the stream, hit 404, and drifted into `INVALID_SOURCE`.
2. **No format check before `/select`.** Even with the direct stream URL, some RadioBrowser stations (for example BBC Afrique Radio) are HLS (`hls=1`, `.m3u8`). Bose SoundTouch speakers cannot play HLS over `/select`, so playback would still fail asynchronously with no user-visible feedback.

This mirrors the failure mode addressed for TuneIn in [ADR 0001](0001-tunein-playback-preflight.md): the `/select` request returns 200, the speaker silently transitions to `INVALID_SOURCE`, and the user has no idea why nothing started playing.

## Decision

1. **Use the direct stream URL as `<ContentItem location>`.**
   - `RadioBrowserStation.PlaybackLocation` now returns `StreamUrl` (the resolved RadioBrowser URL, falling back to `url`).
   - The `/select` source is `URL` — matching what `soundtouch-web`'s `HandlePlayRadioBrowser` already does for the same flow.

2. **Preflight RadioBrowser playback in MAUI before `/select`.**
   - Inspect the RadioBrowser metadata we already have: `hls`, the URL scheme, and the file extension.
   - Block HLS streams (`hls=1` or `.m3u8`) — the speaker cannot play them.
   - Block indirect playlist targets (`.pls`, `.m3u`) — the speaker handles these unreliably, same constraint we hit for TuneIn.
   - Block empty / non-`http(s)` URLs.
   - Allow direct stream URLs.
   - This is intentionally metadata-only — no extra HTTP round trip — because RadioBrowser already gives us enough to make the call.

3. **Surface failures in the in-viewport Browse error banner.**
   - Reuse the existing banner pattern from [ADR 0001](0001-tunein-playback-preflight.md).
   - Tag the activity with the preflight reason so the Aspire dashboard shows why playback was blocked.

## Consequences

### Positive

- The speaker never receives a phantom URL or a known-unplayable stream, so it stops drifting into `INVALID_SOURCE` from RadioBrowser selections.
- Users get an immediate, in-viewport explanation when a station can't be played, instead of silence.
- The MAUI app stays architecturally independent from `soundtouch-service` — no proxy hop required.

### Negative

- HLS stations (a non-trivial slice of RadioBrowser content, including most BBC live radio) are blocked outright. The speaker fundamentally can't play them, so this is a correctness improvement rather than a regression, but the user-facing pool of working stations is smaller.
- `.pls`/`.m3u` stations are blocked even though some might work — same trade-off as TuneIn ADR 0001.

## Follow-up

If blocked RadioBrowser stations prove common, the next step is a small client-side resolver that:

- Fetches `.pls`/`.m3u` playlists and extracts the first direct stream URL.
- Continues to refuse HLS unless/until the speaker grows real HLS support.

That would be a separate decision because it adds I/O, parsing, and edge cases for a workflow that is otherwise pure metadata today.
