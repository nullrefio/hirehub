import 'dart:io';
import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:crypto/crypto.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/app/theme/app_tokens.dart';

/// Fails if a Flutter project-template default (launcher icons, launch images, names, colours, store
/// identifiers) reappears, e.g. after `flutter create .` or a careless `flutter_launcher_icons` run
/// with the wrong config. Runs from the package root (`flutter test`).
void main() {
  String read(String path) => File(path).readAsStringSync();
  List<File> filesUnder(String dir, {bool Function(File f)? where}) => Directory(dir)
      .listSync(recursive: true)
      .whereType<File>()
      .where((f) => where == null || where(f))
      .toList();
  String sha(File f) => sha256.convert(f.readAsBytesSync()).toString();

  // sha256 of every PNG in the Flutter 3.47 project templates (app android/ios, add-to-app module).
  const flutterDefaultPngHashes = <String>{
    '23c13d463f5dca5c1f14a14934003601c29f1218fd461016d8a22cef579a665f',
    '285442f69a06b45d9d79df80321815b546473548a37b78819b68959c7b8ed237',
    '2ab64af8ac727ea99c6ab9eaff847f46fbf2a9a0a78a0abcbf3180f3851645b4',
    '3c34e1f298d0c9ea3455d46db6b7759c8211a49e9ec6e44b635fc5c87dfb4180',
    '3db08cb79e7b01b9e81f956e3a0ae10148d0fafde3ea7aa70048df905aa52cfd',
    '3dce99077602f70421c1c6b2a240bc9b83d64d86681d45f2154143310c980be3',
    '4d470bf22d5c17d84edc5f82516d1ba8a1c09559cd761cefb792f86d9f52b540',
    '5925dab509451f9ecbb12ce8a625f9d4c104718ee20caff8b1b51032d1cd8946',
    '6a7c8f0d703e3682108f9662f813302236240d3f8f638bb391e32bfb96055fef',
    '6db7726530d71d3f52cb59793eb691313baa04796e129e1e043c0a58a1bffd2f',
    '7770183009e914112de7d8ef1d235a6a30c5834424858e0d2f8253f6b8d31926',
    '7ab2525f4b86b65d3e4c70358a17e5a1aaf6f437f99cbcc046dad73d59bb9015',
    '809abfe75c440770c13c4e2e46d09603c22053e9d4e0e2275dcb9c1dcfbb2c75',
    '93ae7d494fad0fb30cbf3ae746a39c4bc7a0f8bbf87fbb587a3f3c01f3c5ce20',
    '9dca09f4e5ed5684d3c4dff41f4e8b7cb864b438172d72be069315fa362930f9',
    'baccb205ae45f0b421be1657259b4943ac40c95094ab877f3bcbe12cd544dcbe',
    'bf97f9d3233f33e1389b09f7b8add53741300cb834d6c7a5ca32cbed363a4fb2',
    'c4d9a284c12301d0f50e248ec53ed51a19a10147b774b23308399250b0d44c55',
    'c7c0c0189145e4e32a401c61c9bdc615754b0264e7afae24e834bb81049eaf81',
    'cee565f5e62116569b64980b209fd5ca4b3d3739011f5343250b33a1a2c6eb65',
    'd5ad04de321ef37cacc5a7b960afcce71bdcb96fa020c48249c1545dd1a0f497',
    'e14aa40904929bf313fded22cf7e7ffcbf1d1aac4263b5ef1be8bfce650397aa',
    'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855',
  };

  final allPngs = [
    ...filesUnder('android/app/src', where: (f) => f.path.endsWith('.png')),
    ...filesUnder('ios/Runner/Assets.xcassets', where: (f) => f.path.endsWith('.png')),
  ];

  group('Flutter default assets', () {
    test('no Android or iOS PNG is a Flutter template default', () {
      expect(allPngs, isNotEmpty);
      final defaults = allPngs.where((f) => flutterDefaultPngHashes.contains(sha(f))).map((f) => f.path).toList();
      expect(defaults, isEmpty, reason: 'still the Flutter default image: run flutter_launcher_icons / flutter_native_splash');
    });

    test('the Android launcher references the HireHub adaptive icon, not ic_launcher', () {
      final manifest = read('android/app/src/main/AndroidManifest.xml');
      expect(manifest, contains('android:icon="@mipmap/launcher_icon"'));
      expect(manifest, isNot(contains('@mipmap/ic_launcher"')));
      expect(File('android/app/src/main/res/mipmap-hdpi/ic_launcher.png').existsSync(), isFalse);
      final adaptive = read('android/app/src/main/res/mipmap-anydpi-v26/launcher_icon.xml');
      expect(adaptive, contains('<background'));
      expect(adaptive, contains('<foreground'));
      expect(adaptive, contains('<monochrome'), reason: 'Android 13 themed icons');
      for (final d in ['mdpi', 'hdpi', 'xhdpi', 'xxhdpi', 'xxxhdpi']) {
        expect(File('android/app/src/main/res/mipmap-$d/launcher_icon.png').existsSync(), isTrue, reason: d);
        expect(File('android/app/src/main/res/drawable-$d/ic_launcher_foreground.png').existsSync(), isTrue, reason: d);
        expect(File('android/app/src/main/res/drawable-$d/ic_launcher_monochrome.png').existsSync(), isTrue, reason: d);
      }
      expect(read('android/app/src/main/res/values/colors.xml').toLowerCase(), contains('#6252f0'));
    });

    test('no template launch-screen placeholder is left', () {
      expect(File('ios/Runner/Assets.xcassets/LaunchImage.imageset/README.md').existsSync(), isFalse);
      // The Android launch background is the generated native splash (brand colour + logo), not the white default.
      final launch = read('android/app/src/main/res/drawable/launch_background.xml');
      expect(launch, contains('@drawable/splash'));
      expect(launch, isNot(contains('@android:color/white')));
      expect(read('pubspec.yaml'), contains('flutter_native_splash:'));
    });

    test('the iOS app icon set is complete and the 1024 marketing icon has no alpha channel', () {
      const dir = 'ios/Runner/Assets.xcassets/AppIcon.appiconset';
      final contents = read('$dir/Contents.json');
      final names = RegExp(r'"filename":"([^"]+)"').allMatches(contents).map((m) => m.group(1)!).toSet();
      expect(names, contains('Icon-App-1024x1024@1x.png'));
      expect(names, contains('Icon-App-60x60@3x.png'));
      expect(names, contains('Icon-App-83.5x83.5@2x.png'));
      for (final n in names) {
        expect(File('$dir/$n').existsSync(), isTrue, reason: n);
      }
      for (final n in names) {
        // PNG colour type at byte 25: 2 = RGB, 6 = RGBA (alpha is rejected by App Store Connect for any icon).
        final bytes = File('$dir/$n').readAsBytesSync();
        expect(bytes[25], anyOf(0, 2), reason: '$n must not have an alpha channel');
        expect(String.fromCharCodes(bytes.sublist(1, 4)), 'PNG');
      }
      final marketing = File('$dir/Icon-App-1024x1024@1x.png').readAsBytesSync();
      final w = ByteData.sublistView(marketing, 16, 24);
      expect([w.getUint32(0), w.getUint32(4)], [1024, 1024]);
    });
  });

  group('Names and strings', () {
    test('every platform shows "HireHub"', () {
      expect(read('android/app/src/main/AndroidManifest.xml'), contains('android:label="HireHub"'));
      final plist = read('ios/Runner/Info.plist');
      expect(RegExp(r'<key>CFBundleDisplayName</key>\s*<string>HireHub</string>').hasMatch(plist), isTrue);
      expect(RegExp(r'<key>CFBundleName</key>\s*<string>HireHub</string>').hasMatch(plist), isTrue);
    });

    test('no template text, package name or sample colour leaks into user-visible files', () {
      final forbidden = <Pattern>[
        'Flutter Demo',
        'flutter_application',
        'A new Flutter project',
        'com.example',
        RegExp(r'android:label="(?!HireHub")'),
        RegExp(r'seedColor:\s*Colors\.'),
        'Colors.deepPurple',
        'MyHomePage',
        'You have pushed the button',
      ];
      final files = <File>[
        File('pubspec.yaml'),
        File('android/app/build.gradle.kts'),
        File('android/app/src/main/AndroidManifest.xml'),
        File('ios/Runner/Info.plist'),
        File('ios/Runner/Base.lproj/LaunchScreen.storyboard'),
        ...filesUnder('lib', where: (f) => f.path.endsWith('.dart')),
      ];
      for (final f in files) {
        final text = f.readAsStringSync();
        for (final p in forbidden) {
          expect(text.contains(p) || (p is RegExp && p.hasMatch(text)), isFalse, reason: '${f.path} contains $p');
        }
      }
      expect(read('pubspec.yaml'), isNot(contains('A new Flutter')));
    });

    test('the application id is cc.hirehub.app everywhere', () {
      expect(read('android/app/build.gradle.kts'), contains('applicationId = "cc.hirehub.app"'));
      expect(File('android/app/src/main/kotlin/cc/hirehub/app/MainActivity.kt').existsSync(), isTrue);
      expect(read('ios/Runner.xcodeproj/project.pbxproj'), contains('PRODUCT_BUNDLE_IDENTIFIER = cc.hirehub.app;'));
    });

    test('Material uses the brand violet seed, never a sample colour', () {
      expect(read('lib/app/theme/app_theme.dart'), isNot(contains('Colors.blue')));
      expect(BrandColors.violet.toARGB32(), 0xFF6252F0);
    });
  });

  group('Notification branding', () {
    test('small icon is white on transparent at every density and the accent is the brand violet', () async {
      const sizes = {'mdpi': 24, 'hdpi': 36, 'xhdpi': 48, 'xxhdpi': 72, 'xxxhdpi': 96};
      for (final e in sizes.entries) {
        final file = File('android/app/src/main/res/drawable-${e.key}/ic_stat_hirehub.png');
        expect(file.existsSync(), isTrue, reason: e.key);
        final codec = await ui.instantiateImageCodec(file.readAsBytesSync());
        final image = (await codec.getNextFrame()).image;
        expect([image.width, image.height], [e.value, e.value]);
        final rgba = (await image.toByteData())!;
        var opaque = 0;
        var transparent = 0;
        for (var i = 0; i < rgba.lengthInBytes; i += 4) {
          final a = rgba.getUint8(i + 3);
          if (a == 0) transparent++;
          if (a > 128) {
            opaque++;
            // The decoder hands out premultiplied colour: pure white at alpha a reads as (a, a, a).
            for (var c = 0; c < 3; c++) {
              expect(rgba.getUint8(i + c), closeTo(a, 2), reason: 'only white pixels (${e.key})');
            }
          }
        }
        expect(opaque, greaterThan(20), reason: e.key);
        expect(transparent, greaterThan(opaque ~/ 2), reason: 'mostly transparent (${e.key})');
      }
      final manifest = read('android/app/src/main/AndroidManifest.xml');
      expect(manifest, contains('com.google.firebase.messaging.default_notification_icon'));
      expect(manifest, contains('@drawable/ic_stat_hirehub'));
      expect(manifest, contains('com.google.firebase.messaging.default_notification_color'));
      expect(read('android/app/src/main/res/values/colors.xml').toLowerCase(), contains('name="notification_accent">#6252f0<'));
      final transport = read('lib/core/push/push_transport.dart');
      expect(transport, contains("_smallIcon = 'ic_stat_hirehub'"));
      expect(transport, isNot(contains("'@mipmap/launcher_icon'")));
    });
  });
}
