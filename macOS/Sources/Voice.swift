import SwiftUI
import AppKit
import AVFoundation
import Speech

/// Microphone access starts with a user action, never when the app starts.
final class Dictation: ObservableObject {
    @Published var text = ""
    @Published var message = "仅使用本机识别。点击开始后，系统可能询问麦克风和语音识别权限。"
    @Published var active = false
    @Published var requesting = false
    private let engine = AVAudioEngine()
    private var recognizer: SFSpeechRecognizer?
    private var request: SFSpeechAudioBufferRecognitionRequest?
    private var speechTask: SFSpeechRecognitionTask?
    private var tapInstalled = false
    private var generation = UUID()
    private var timeout: Timer?

    func start() {
        guard !active && !requesting else { return }
        let current = UUID()
        generation = current
        requesting = true
        message = "正在确认语音识别和麦克风权限…"
        SFSpeechRecognizer.requestAuthorization { [weak self] access in
            DispatchQueue.main.async {
                guard let self, self.generation == current else { return }
                guard access == .authorized else {
                    self.stop("未获语音识别权限。可以直接在下方编辑文字。")
                    return
                }
                AVCaptureDevice.requestAccess(for: .audio) { [weak self] ok in
                    DispatchQueue.main.async {
                        guard let self, self.generation == current else { return }
                        guard ok else { self.stop("未获麦克风权限，请检查系统隐私设置。"); return }
                        self.record(current)
                    }
                }
            }
        }
    }

    private func record(_ current: UUID) {
        guard let service = SFSpeechRecognizer(locale: Locale(identifier: "zh-CN")),
              service.isAvailable, service.supportsOnDeviceRecognition else {
            stop("本机中文识别不可用。可在文本框里使用 macOS 自带的听写快捷键。")
            return
        }
        let input = engine.inputNode
        let format = input.outputFormat(forBus: 0)
        guard format.channelCount > 0, format.sampleRate > 0 else { stop("没有可用的音频输入设备。"); return }
        let job = SFSpeechAudioBufferRecognitionRequest()
        job.requiresOnDeviceRecognition = true
        job.shouldReportPartialResults = true
        recognizer = service
        request = job
        let prefix = text.isEmpty ? "" : text + "\n"
        speechTask = service.recognitionTask(with: job) { [weak self] result, error in
            DispatchQueue.main.async {
                guard let self, self.generation == current else { return }
                if let result { self.text = prefix + result.bestTranscription.formattedString }
                if error != nil { self.stop("识别已中断，已保留收到的文字。") }
                else if result?.isFinal == true { self.stop("听写完成。") }
            }
        }
        input.installTap(onBus: 0, bufferSize: 1024, format: format) { buffer, _ in job.append(buffer) }
        tapInstalled = true
        do { engine.prepare(); try engine.start() }
        catch { stop("无法打开麦克风，请检查系统设置。"); return }
        requesting = false
        active = true
        message = "正在听写普通话，最长 60 秒。关闭窗口会停止听写并清空文字。"
        timeout = Timer.scheduledTimer(withTimeInterval: 60, repeats: false) { [weak self] _ in
            self?.stop("本次已停止，点击开始可以继续追加。")
        }
    }

    func stop(_ reason: String = "已停止。") {
        generation = UUID()
        timeout?.invalidate(); timeout = nil
        if engine.isRunning { engine.stop() }
        if tapInstalled { engine.inputNode.removeTap(onBus: 0); tapInstalled = false }
        request?.endAudio()
        speechTask?.cancel()
        speechTask = nil; request = nil; recognizer = nil
        active = false; requesting = false; message = reason
    }
}

struct DictationView: View {
    @ObservedObject var voice: Dictation
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Label("中文听写", systemImage: voice.active ? "waveform" : "mic").font(.title2.bold())
            Text(voice.message).font(.callout).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            TextEditor(text: $voice.text).font(.body).frame(minHeight: 110)
                .disabled(voice.active || voice.requesting)
                .overlay(RoundedRectangle(cornerRadius: 6).stroke(Color.secondary.opacity(0.28)))
            HStack {
                Button(voice.active || voice.requesting ? "停止" : "开始听写") {
                    if voice.active || voice.requesting { voice.stop() } else { voice.start() }
                }.buttonStyle(.borderedProminent)
                Spacer()
                Button("清空") { voice.text = "" }.disabled(voice.text.isEmpty || voice.active || voice.requesting)
                Button("复制文字") {
                    NSPasteboard.general.clearContents()
                    NSPasteboard.general.setString(voice.text, forType: .string)
                    if !voice.active { voice.message = "已复制到系统剪贴板。" }
                }.disabled(voice.text.isEmpty)
            }
        }.padding(22).frame(minWidth: 376, minHeight: 285)
    }
}
