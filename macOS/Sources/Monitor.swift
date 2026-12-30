import SwiftUI
import AppKit

// Set the level on this document window. Settings, alerts, and windows owned by
// other applications keep their original behavior.
struct WindowLevel: NSViewRepresentable {
    var pinned: Bool
    final class Anchor: NSView {
        var pinned = false { didSet { apply() } }
        override func viewDidMoveToWindow() { super.viewDidMoveToWindow(); apply() }
        private func apply() {
            let level: NSWindow.Level = pinned ? .floating : .normal
            if let window, window.level != level { window.level = level }
        }
    }
    func makeNSView(context: Context) -> Anchor { Anchor() }
    func updateNSView(_ view: Anchor, context: Context) { view.pinned = pinned }
}

struct Monitor: View {
    @ObservedObject var model: Dashboard
    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                Image("Marble").resizable().scaledToFit().frame(width: 38, height: 38)
                    .accessibilityHidden(true)
                Text("Billy").font(.title.bold())
                Divider().frame(height: 23)
                Picker("View", selection: $model.page) {
                    ForEach(Page.allCases, id: \.self) { page in Text(page.rawValue).tag(page) }
                }.pickerStyle(.segmented).labelsHidden().fixedSize()
                Spacer()
                Circle().fill(model.status == "Live" ? Color.green : model.status == "Starting" ? Color.secondary : Color.orange)
                    .frame(width: 7, height: 7).accessibilityHidden(true)
                Text(model.status)
                    .foregroundStyle(.secondary)
                Picker("History", selection: Binding(get: { model.duration }, set: { model.setDuration($0) })) {
                    ForEach([60, 300, 900], id: \.self) { Text("\($0 / 60) min").tag($0) }
                }.labelsHidden().frame(width: 88)
            }
            .padding(.horizontal, 18).padding(.vertical, 10)
            Divider()
            ScrollView {
                Panels(model: model).padding(16)
            }
            Divider()
            HStack {
                Text("\(model.rows.count) readable processes")
                Spacer()
                if model.privateMode { Label("Private", systemImage: "eye.slash") }
                Text("Sampled " + Format.time(model.last?.time)).monospacedDigit()
            }.font(.callout).foregroundStyle(.secondary).padding(.horizontal, 18).padding(.vertical, 8)
        }
        .toolbar {
            ToolbarItemGroup(placement: .primaryAction) {
                Button { model.togglePause() } label: {
                    Label(model.paused ? "Resume" : "Pause", systemImage: model.paused ? "play.fill" : "pause.fill")
                }.help(model.paused ? "Resume sampling" : "Pause sampling")
                Toggle(isOn: $model.pinned) {
                    Label("Keep on top", systemImage: model.pinned ? "pin.fill" : "pin")
                }.toggleStyle(.button).help(model.pinned ? "Restore normal window level" : "Keep above normal windows")
                Menu {
                    DisplayOptions(model: model)
                } label: { Label("Display", systemImage: "slider.horizontal.3") }.help("Display options")
            }
        }
        .background(WindowLevel(pinned: model.pinned))
        .frame(minWidth: 850, minHeight: 545)
        .preferredColorScheme(model.theme.scheme)
        .onChange(of: model.privateMode) { _, hidden in if hidden { model.search = "" } }
        .onChange(of: model.page) { _, page in if page != .timeline { model.selected = nil } }
        .task { await model.sampleLoop() }
    }
}

struct DisplayOptions: View {
    @ObservedObject var model: Dashboard
    var body: some View {
        Picker("Appearance", selection: $model.theme) {
            ForEach(Appearance.allCases, id: \.self) { style in Text(style.rawValue).tag(style) }
        }
        Toggle("Smooth motion", isOn: $model.smooth)
        Toggle("Hide names and IDs", isOn: $model.privateMode)
    }
}

#if !TEST
@main
struct BillyMonitor: App {
    @StateObject private var model = Dashboard()

    var body: some Scene {
        Window("Billy Monitor", id: "monitor") {
            Monitor(model: model)
        }
        .defaultSize(width: 1050, height: 780)
        .commands {
            CommandMenu("Monitor") {
                Button(model.paused ? "Resume" : "Pause") { model.togglePause() }
                    .keyboardShortcut("l", modifiers: [.command, .shift])
                Toggle("Keep on top", isOn: $model.pinned)
                    .keyboardShortcut("p", modifiers: [.command, .option])
                Button("CPU peak") { model.peak() }
                    .keyboardShortcut("k", modifiers: [.command, .option])
                Divider()
                ForEach(Array(Page.allCases.enumerated()), id: \.offset) { index, page in
                    Button(page.rawValue) { model.page = page }
                        .keyboardShortcut(KeyEquivalent(Character(String(index + 1))), modifiers: [.command])
                }
                Divider()
                DisplayOptions(model: model)
            }
        }
    }
}
#endif
