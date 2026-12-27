# HireHub demo video

Scripted pipeline (ported from `C:\code\npi\demo`): Playwright drives https://hirehub.cc and a CDP screencast
records the page (cursor + click ripple are drawn in-page), Remotion composes the cuts with captions, section chips and
brand cards, Gemini TTS voices them. See `../DEMO-VIDEO-PLAN.md`.

```
npm i
node capture/run.mjs [s2 s6 ...]      # capture scenes (all if none) -> capture/out/<id>.mp4 ; needs Chromium (CHROME_PATH)
node scripts/tts.mjs --ssml-only      # words/second table
GEMINI_API_KEY=... node scripts/tts.mjs   # synthesize audio/<Cut>-<id>.wav
node scripts/render-all.mjs           # prepare + render every cut + poster + .srt  -> out/
```

Before capturing: re-seed hirehub.cc (`docker compose run --rm --no-deps mockdata`), because dates are relative to now.
Scenes s6 (drag, cancelled), s13 (renewal reminder) write records: re-seed after capture.
Personas sign in via the `/demo` picker (storageState in `capture/.auth`, git-ignored); the password is never typed.
Real job-board names are replaced on screen by fictional ones (`RENAMES` in `capture/lib.mjs`), and `guard()` fails a take
if a real name, `test123456` or `localhost` is visible.
Edit narration in `voiceover.json`; edit scene actions in `capture/scenes.mjs`.
