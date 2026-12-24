# Signing for a release: what is needed from the owner

No release signature exists today. The macOS app is signed ad hoc, the Windows program and the iOS device app are
not signed, and nothing is notarized. This file lists what real signing needs, where each thing goes on our side, and
what happens today without it.

What is said about our side is read from the build scripts (`build.sh`, `packaging/macos/`, `tools/release.sh`,
`src/iOS/iOS.csproj`). Where a line says **not tried**, nobody ran it here: no certificate of any kind was ever
used with these scripts. Where a line says **not checked**, it is about Apple's or Microsoft's rules as remembered
when this was written (2026-12-24) and was not looked up; check it before paying for anything.

The same holds for every other line about Apple's or Microsoft's side, also where it carries no mark: that one
membership serves macOS and iOS, where certificates, App IDs and app-specific passwords are made, the `notarytool`,
`stapler` and `signtool` command lines, the signing properties of the .NET build and what they produce, TestFlight
and its testers, and the upload tools. All of it is written as remembered, and none of it was looked up or tried.

## The short list

1. One Apple Developer Program membership (it serves macOS and iOS).
2. On the Mac that builds: a Developer ID Application certificate in the keychain, and notarization credentials
   stored in the keychain under a profile name.
3. For iOS: an App ID for `com.isleep2late.devkit`, an Apple Distribution certificate, a provisioning profile for
   the chosen way of distribution, and a decision which way that is (ad hoc, TestFlight, or users signing it
   themselves).
4. For Windows: a code-signing certificate, and a Windows machine that can reach its key.

## macOS

What the scripts do today:

- `./build.sh mac-app <rid>` runs `packaging/macos/sign.sh`. The identity is `IS2L_MAC_SIGN_ID`; when it is unset
  the signature is ad hoc.
- Every program and library file, and every other file in `Contents/MacOS`, is signed with `--options runtime`
  (the hardened runtime). With a real identity the script asks for a secure timestamp (`--timestamp`, which needs
  the network); ad hoc it asks for none.
- The main program and the bundle carry the entitlements of `packaging/macos/entitlements.plist`:
  `com.apple.security.cs.allow-jit`, `com.apple.security.cs.allow-unsigned-executable-memory` and
  `com.apple.security.cs.disable-library-validation`. The script stops when the main program does not carry
  `allow-jit`.
- The script verifies with `codesign --verify --deep --strict`, and with a real identity it also asks `spctl` and
  says that a refusal is expected before notarization.
- `./build.sh mac-dmg <rid>` makes the disk image. It does not sign the image, does not notarize and does not
  staple.
- The bundle identifier is `com.isleep2late.devkit.desktop`, the version comes from the build, the build number is
  the commit count unless `IS2L_MAC_BUILD_NUMBER` is set, and the minimum system is macOS 12.0.

| What | What the owner does or buys | Where it goes on our side | Today without it |
|---|---|---|---|
| Apple Developer Program membership | Enrol at developer.apple.com; it is paid by the year (price **not checked**) | Nothing takes it directly; the next two rows need it | Only the ad-hoc signature is possible |
| Developer ID Application certificate | Create it in the developer account under Certificates, Identifiers and Profiles, or in Xcode's account settings; it and its private key then sit in the keychain of the build Mac. `security find-identity -v -p codesigning` prints its exact name | `IS2L_MAC_SIGN_ID="Developer ID Application: <name> (<team id>)" tools/release.sh macos-arm64`, and the same for `macos-x64`. The variable is read by `packaging/macos/sign.sh`. **Not tried** | `sign.sh` signs ad hoc and says so: good for the Mac that built it; a download is not trusted on another Mac and cannot be notarized. What a second Mac says was never seen: none was used |
| Notarization, credentials in the keychain | Once on the build Mac: `xcrun notarytool store-credentials <profile> --apple-id <Apple ID> --team-id <team id> --password <app-specific password>`. The app-specific password is made in the Apple ID account. Then for each disk image: `xcrun notarytool submit <dmg> --keychain-profile <profile> --wait` and `xcrun stapler staple <dmg>` | **The Kit's scripts have no notarization step and no variable for it.** It would go after `./build.sh mac-dmg <rid>`: a new `packaging/macos/notarize.sh` that takes the profile name from a variable (for example `IS2L_MAC_NOTARY_PROFILE`), signs the image with the same identity, submits it and staples it, called by `tools/release.sh` when that variable is set. It is not written because it cannot be tried without the certificate | The disk image is not notarized. An app signed with a Developer ID and not notarized is refused by Gatekeeper as a download (**not checked** on the current macOS) |
| Hardened runtime and entitlements | Nothing to buy; they are in already | `packaging/macos/sign.sh` and `packaging/macos/entitlements.plist`, as listed above | They are applied to the ad-hoc signature too. Whether Apple's notarization accepts this set of three was never tried, because nothing was ever submitted |

Both Mac packages (`osx-arm64` and `osx-x64`) are signed the same way on the same Mac; the Intel package is built
on Apple Silicon.

## iOS

What the scripts do today:

- `./build.sh ios` builds `src/iOS/iOS.csproj` for `ios-arm64` in Release with `-p:EnableCodeSigning=false` and
  `-p:CodesignRequireProvisioningProfile=false`. The result is the unsigned `artifacts/ios/Is2l.DevKit.app`.
  `tools/release.sh ios` zips it as `is2l-dev-kit-<version>-ios-arm64-unsigned.zip`. No `.ipa` is made.
- The bundle identifier is `com.isleep2late.devkit` (`ApplicationId` in `src/iOS/iOS.csproj`). The shown version
  is the number part of the build's version. The build number (`ApplicationVersion`) is fixed at 1.
- `./build.sh ios-sim` signs the simulator app ad hoc. That signature is for the simulator only.
- No variable and no command of ours takes a certificate or a provisioning profile.
- Nothing was ever installed or run on an iPhone or iPad.

| What | What the owner does or buys | Where it goes on our side | Today without it |
|---|---|---|---|
| Apple Developer Program membership | The same membership as for macOS | Nothing takes it directly | No distribution certificate and no profile can be made |
| App ID | Register `com.isleep2late.devkit` as an App ID under Certificates, Identifiers and Profiles | The identifier is already in `src/iOS/iOS.csproj` | No profile can name the app |
| Distribution certificate | Create an Apple Distribution certificate in the developer account; it and its key sit in the keychain of the build Mac | **No place yet.** The .NET build takes it as the property `CodesignKey`. A signed build needs a new target beside `./build.sh ios` (for example `ios-ipa`) that leaves out the two unsigned options and runs `dotnet publish` with `-p:CodesignKey=...`, `-p:CodesignProvision=...` and `-p:ArchiveOnBuild=true` to make an `.ipa`. **Not tried** | The app is unsigned; no device installs it |
| Provisioning profile | Create it in the developer account for that App ID and certificate, download it and install it on the build Mac | The property `CodesignProvision` on the same new target. **Not tried** | The same |
| Build number | Nothing to buy | `ApplicationVersion` in `src/iOS/iOS.csproj` is 1; an upload to App Store Connect needs a higher number each time (**not checked**), so the new target has to set it, as the Mac bundle does with the commit count | No effect while nothing is uploaded |

The three ways to get the app onto a device, and what each needs beyond the rows above:

- **Ad hoc distribution.** An Ad Hoc provisioning profile that lists the identifier (UDID) of every device that may
  install the app; each tester's device is registered in the developer account first, and the number of devices
  per year is limited (**not checked**: 100 of each kind). The signed `.ipa` is then handed out directly.
- **TestFlight.** An app record for the bundle identifier in App Store Connect, an App Store provisioning
  profile, and an upload of the signed `.ipa` (with Xcode or Apple's Transporter). Testers inside the team get a
  build at once; testers outside it get it after Apple's beta review; a build stays available for a limited time
  (**not checked**: 90 days).
- **Sideloading, the user signs it.** The unsigned zip that `tools/release.sh ios` makes is the input: a user signs
  the app with their own Apple account and installs it on their own device. Nothing of ours does this and it was
  never tried; how long such a signature lasts with a free account was **not checked**.

## Windows

What the scripts do today:

- `./build.sh desktop win-x64` or `win-arm64` publishes to `artifacts/desktop/<rid>`, and `./build.sh win-zip
  <rid>` zips that folder. The Kit's own program and libraries in it are not signed (`tools/release.sh` reads
  this for `is2l-dev-kit.exe` and says so in its result). Libraries of the .NET runtime carry a signature block;
  27 libraries of other makers in the zip carry none (23 Avalonia libraries, MicroCom.Runtime, SharpCompress,
  Tmds.DBus.Protocol and ZstdSharp; scanned on 2026-12-24, see note 15 of `docs/PLATFORM-STATUS.md`). Whose
  signatures are in the zip and whether they are valid was not checked. No variable and no command of ours
  signs anything.
- The packages are cross-built on a Mac. Microsoft's `signtool` runs on Windows.
- In the Windows virtual machine the copies carried no download mark, so what SmartScreen says about our zips
  was never seen.

| What | What the owner does or buys | Where it goes on our side | Today without it |
|---|---|---|---|
| Code-signing certificate | Buy one from a certificate authority. The authorities issue it with the private key on a hardware token or in their signing service, not as a file (**not checked** for the authority chosen) | **No place yet.** `is2l-dev-kit.exe`, and the Kit's own `.dll` files if that is wanted, would be signed in `artifacts/desktop/win-<arch>` after `./build.sh desktop win-<arch>` and before `./build.sh win-zip <rid>`, because the zip is made from that folder. On Windows that is `signtool sign /fd SHA256 /tr <the authority's timestamp address> /td SHA256 /n "<name on the certificate>" <file>`, checked with `signtool verify /pa <file>`. `tools/release.sh windows-x64` runs the two steps back to back today; it needs a step between them, or the signing is done on a Windows machine that then makes the zip. **Not tried** | The program has no publisher name. For a downloaded copy Windows shows its SmartScreen warning about an unrecognised app from an unknown publisher, and the user has to choose to run it anyway (**not checked**, and not seen in our runs) |
| SmartScreen reputation | Nothing more to buy | Nothing on our side | Even with a certificate a new program can be warned about until enough people have run it; how this goes for the certificate kind chosen was **not checked** |

Both zips (`win-x64` and `win-arm64`) need the same signing.

## What is not decided

- Which of the three iOS ways is wanted. It decides which profile is made and whether an App Store Connect
  record is needed.
- Whether a Windows certificate is bought for this release, or the zips go out unsigned with a line in the
  release notes about the warning.
- On which Mac the Developer ID key lives: the scripts sign on the Mac that builds.
