import SwiftUI

@main
struct GoTonIOSApp: App {
    var body: some Scene {
        WindowGroup {
            ContentView()
        }
    }
}

struct ContentView: View {
    var body: some View {
        VStack(spacing: 16) {
            Text("GoOS / GoTon")
                .font(.largeTitle).bold()
            Text("by GoSo Softwares")
                .foregroundColor(.secondary)
            Text("iOS companion launcher (GoTon runtime bridge)")
                .multilineTextAlignment(.center)
            List {
                Label("GoTon 1.0.9 compatibility profile", systemImage: "gamecontroller")
                Label("GoOS Gaming Mode profile", systemImage: "sparkles")
                Label("Linux Desktop profile (remote/stream)", systemImage: "display")
                Label("Snapdragon/Android companion via GoDroid", systemImage: "link")
            }
        }
        .padding()
    }
}
