import XCTest

/// Real touches, as iOS delivers them. What the game made of them is in its test-log.txt.
final class FingerTests: XCTestCase {
	func testFingers() {
		let app = XCUIApplication(bundleIdentifier: "io.github.darkinversion.threedvelocity.trial")
		app.launchEnvironment["TDV_SIMULATOR_TEST"] = "1"
		app.launch()
		sleep(15)
		let area = app.otherElements["Game area"].firstMatch
		XCTAssertTrue(area.waitForExistence(timeout: 20))
		area.tap(withNumberOfTaps: 2, numberOfTouches: 1)
		sleep(8)
		area.swipeRight()
		sleep(2)
		area.tap(withNumberOfTaps: 1, numberOfTouches: 3)
		sleep(2)
		area.tap(withNumberOfTaps: 1, numberOfTouches: 4)
		sleep(2)
		XCTAssertEqual(app.state, .runningForeground)
	}
}
