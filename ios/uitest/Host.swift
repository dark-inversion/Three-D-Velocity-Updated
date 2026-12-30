import SwiftUI

// Xcode wants an app to attach the test to. The test itself opens the game.
@main struct Host: App {
	var body: some Scene { WindowGroup { Text("Host") } }
}
