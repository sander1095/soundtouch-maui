# ADR 0001: Preflight TuneIn playback and surface failures in-viewport

- **Status:** Accepted
- **Date:** 2026-05-28

## Context

The MAUI app plays TuneIn stations by sending a `TUNEIN` `ContentItem` to the speaker with a relative TuneIn playback location such as `/v1/playback/station/s6854`.

That payload shape is correct and matches the existing `soundtouch-web` flow. However, investigation showed that some TuneIn stations still fail after selection for reasons outside the app:

- direct stations like `s322692` (`Powerhitz.com - Lit Hip Hop`) go to `PLAY_STATE`
- indirect stations like `s6854` (`BBC Radio Sheffield`) go `BUFFERING_STATE -> INVALID_SOURCE`
- TuneIn resolves `s6854` to a non-direct `.pls` target, and that target currently returns `HTTP 410 Gone`

So the main problem is not the MAUI `/select` payload. It is that some TuneIn stations resolve to targets the speaker cannot play reliably, or that are stale upstream.

At the same time, the existing Browse error UX was weak:

- failures were only shown in a footer banner
- on longer result lists that footer is often outside the viewport
- users could miss the failure and only notice that playback never started

## Decision

We will use the conservative client-side mitigation first:

1. **Preflight TuneIn playback in MAUI before calling `/select`.**
   - Resolve the TuneIn station with `Tune.ashx`
   - Allow playback when TuneIn returns a direct stream target
   - Block playback when TuneIn returns a known-incompatible placeholder or an indirect playlist target that this direct MAUI path cannot play reliably yet

2. **Show those failures in an in-viewport Browse error banner.**
   - Reuse the visible error-banner pattern already present on `MainPage`
   - Keep non-error status messages separate from failure messaging

## Consequences

### Positive

- Users get a clear error immediately instead of the speaker drifting into `INVALID_SOURCE`
- The app no longer treats upstream/dead TuneIn targets as if they were successful play requests
- The decision preserves the architecture that MAUI remains independent from `soundtouch-service`

### Negative

- Some TuneIn stations that might be recoverable with a richer resolver are blocked for now
- The app does not yet attempt to expand indirect TuneIn playlist targets into a custom playable stream

## Follow-up

If blocked TuneIn stations prove common and worth recovering, the next step is a richer client-side TuneIn resolver/fallback path. That would be a separate decision because it adds more code, more edge cases, and more divergence from the current simple direct-speaker architecture.
