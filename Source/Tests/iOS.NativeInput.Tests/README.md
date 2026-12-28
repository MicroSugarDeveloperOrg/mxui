# iOS native input verification host

This test-only application uses real Mxui TextBox models, their iOS handlers, a framework Grid and UIKit windows. It runs the shared Apple image pixel assertions and native read-only mutation guards, then exposes fields for touch verification. It is not a sample application or a performance probe.

Use a matching Xcode/.NET iOS workload and a booted iOS simulator. From the repository root:

```sh
dotnet build Source/Tests/iOS.NativeInput.Tests/iOS.NativeInput.Tests.csproj -c Release -r iossimulator-arm64
```

Install and launch the generated app using simctl with bundle identifier `com.microsugar.mxui.nativeinputprobe`. The native host must show `PASS native guards; readonly`; logs include `MXUI_IOS_IMAGE_PIXELS_PASS` and `MXUI_NATIVE_READONLY_PASS`. Do not count a build alone as a runtime pass.

The XCTest project in UITests activates that installed app, selects/copies read-only Unicode text, pastes it into a writable field, toggles editing and checks model updates. Run with the actual booted device identifier:

```sh
xcrun xcodebuild test -project Source/Tests/iOS.NativeInput.Tests/UITests/GalleryUITests.xcodeproj -scheme GalleryUITests -destination 'platform=iOS Simulator,id=DEVICE_ID' -parallel-testing-enabled NO CODE_SIGNING_ALLOWED=NO
```

This XCTest project targets iOS 26.1 simulators. It emits screenshots and `MXUI_IOS_READONLY_UI_PASS` on success. Record this as simulator XCTest, not computer-use, real-device, VoiceOver or system-IME acceptance. The read-only guards and disabled-field checks run on separate editors before the interactive UI is attached, avoiding cross-scenario native state. The framework parent manages layout when text changes.

Launch the same host with `--verify-popups` for UIKit popup lifecycle checks.
Look for `MXUI_IOS_POPUPS_PASS`. The drawing case uses an IPopupDrawingSurface
test double and the same Open command as NativeDrawingPopupHost. The interactive
dismissal callback is injected after a UIKit dismissal, without a simulated tap.
