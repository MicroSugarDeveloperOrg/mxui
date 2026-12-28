import XCTest
import XCUIAutomation
final class GalleryUITests: XCTestCase {
 func testActions() throws {
  continueAfterFailure = false
  let app = XCUIApplication(bundleIdentifier: "com.microsugar.mxui.nativeinputprobe")
  app.activate()
  XCTAssertTrue(app.wait(for: .runningForeground, timeout: 15))
  print("MXUI_INITIAL_AX\n\(app.debugDescription)")
  let ro = app.descendants(matching: .any)["ReadOnlyField"].firstMatch
  let target = app.textFields["CopyTarget"]
  XCTAssertTrue(ro.waitForExistence(timeout: 10))
  XCTAssertTrue(app.staticTexts["ProbeStatus"].label.contains("PASS native guards; readonly"))
  func shot(_ name: String) { let a = XCTAttachment(screenshot: XCUIScreen.main.screenshot()); a.name=name; a.lifetime = .keepAlways; add(a) }
  ro.tap()
  XCTAssertEqual(ro.value as? String, "Read only 文本")
  XCTAssertFalse(app.keyboards.firstMatch.exists)
  ro.press(forDuration: 1.2)
  print("MXUI_READONLY_MENU\n\(app.debugDescription)")
  shot("readonly-menu")
  let selectAll = app.menuItems["Select All"].firstMatch
  if selectAll.waitForExistence(timeout: 3) { selectAll.tap() }
  else if app.buttons["Select All"].firstMatch.exists { app.buttons["Select All"].firstMatch.tap() }
  let copy = app.menuItems["Copy"].firstMatch
  if copy.waitForExistence(timeout: 3) { copy.tap() }
  else { let button = app.buttons["Copy"].firstMatch; XCTAssertTrue(button.exists); button.tap() }
  target.tap()
  target.press(forDuration: 1.2)
  let paste = app.menuItems["Paste"].firstMatch
  if paste.waitForExistence(timeout: 3) { paste.tap() }
  else { let button=app.buttons["Paste"].firstMatch; XCTAssertTrue(button.exists); button.tap() }
  XCTAssertEqual(target.value as? String, "Read only 文本")
  shot("readonly-selection-copy-paste")
  app.buttons["Toggle read only"].tap()
  ro.tap(); ro.typeText("x")
  XCTAssertTrue((ro.value as? String ?? "").contains("x"))
  XCTAssertTrue(app.staticTexts["ProbeStatus"].label.contains("writable"))
  shot("restored-editing")
  app.buttons["Toggle read only"].tap()
  app.buttons["Assign model text"].tap()
  XCTAssertEqual(ro.value as? String, "VM updated")
  ro.tap()
  XCTAssertFalse(app.keyboards.firstMatch.exists)
  XCTAssertTrue(app.staticTexts["ProbeStatus"].label.contains("readonly"))
  shot("dynamic-readonly-model-update")
  print("MXUI_IOS_READONLY_UI_PASS")
 }
}
