# Store assets and listing copy

Everything needed to fill in the Google Play Console and App Store Connect forms for HireHub (`cc.hirehub.app`).
Copy lives in Markdown (paste-ready, with the store's character limits), images are generated from the brand tokens and logo.

```
store/
  play/
    listing.md              title, short + full description, categorisation, contact details
    data-safety.md          answers for the Data safety form
    content-rating.md       IARC questionnaire answers
    review-access.md        "App access" instructions for Play review (placeholders, see documentation/mobile-app-review.md)
    assets/icon-512.png                    Play icon, 512x512 PNG, no alpha
    assets/feature-graphic-1024x500.png    feature graphic, no alpha
    assets/screenshots/*.png               phone screenshots 1080x1920 (6, branded frames)
  ios/
    listing.md              name, subtitle, promotional text, description, keywords, URLs, categories, age rating
    privacy-nutrition-label.md   answers for "App Privacy"
    review-notes.md         text for "App Review Information" (placeholders)
    screenshots-6.7in/*.png iPhone 6.7" screenshots 1290x2796 (6, branded frames)
```
The App Store icon is `ios/Runner/Assets.xcassets/AppIcon.appiconset/Icon-App-1024x1024@1x.png` (no alpha); Xcode picks it up from the archive.

## Regenerating the images

`python3 tool/generate_brand_assets.py store` (Pillow only; fonts: Poppins stands in for Bricolage Grotesque, which only the app uses).
Screenshots are framed versions of the widget-test goldens (`HIREHUB_SHOTS_DIR=<dir> flutter test test/tools/recruiter_shots_test.dart` and
`candidate_shots_test.dart`; the generator reads `<dir>/<name>-light.png`, default `~/shots`). They are renderings of the real screens with demo data,
not device captures: before the first submission take real captures on a device or simulator (`flutter run`, demo tenant) and replace them if you
want pixel-exact status bars. iPad screenshots are not needed while the app is iPhone-only in the listing (`TARGETED_DEVICE_FAMILY` still includes iPad:
add iPad 13" screenshots or restrict the device family before submitting).
Icon and notification icon: `dart run flutter_launcher_icons`, `dart run flutter_native_splash:create` and `python3 tool/generate_brand_assets.py notification`.

URLs used in both listings: marketing https://hirehub.cc, support https://hirehub.cc/contact, privacy https://hirehub.cc/privacy-app
(draft text: owner or counsel must finalise before submission, see the website's `legal.config.ts`).
