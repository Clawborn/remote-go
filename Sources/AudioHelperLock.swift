import Darwin
import Foundation

// One audio helper at a time. Two helpers would each see the other reading the loopback
// device, and neither would ever stop capturing.
enum AudioHelperLock {
    private static var descriptor: Int32 = -1

    /// Takes over from a helper that outlived its app. Returns false if the holder
    /// still belongs to a running app, which matches running two copies side by side.
    static func acquire() -> Bool {
        let folder = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("Remote Go", isDirectory: true)
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let file = open(folder.appendingPathComponent("audio-helper.lock").path, O_RDWR | O_CREAT | O_CLOEXEC, 0o600)
        guard file >= 0 else { return false }
        descriptor = file

        if !lock(file, attempts: 1) {
            guard let holder = readPID(file), isOrphanedHelper(holder) else { return false }
            kill(holder, SIGTERM)
            if !lock(file, attempts: 40) {
                // CoreAudio calls can block, so a stuck helper may never handle SIGTERM.
                guard isOrphanedHelper(holder) else { return false }
                kill(holder, SIGKILL)
                guard lock(file, attempts: 20) else { return false }
            }
        }
        let pid = Array(String(getpid()).utf8)
        ftruncate(file, 0)
        _ = pwrite(file, pid, pid.count, 0)
        return true
    }

    private static func lock(_ file: Int32, attempts: Int) -> Bool {
        for attempt in 0..<attempts {
            if flock(file, LOCK_EX | LOCK_NB) == 0 { return true }
            if attempt + 1 < attempts { usleep(50_000) }
        }
        return false
    }

    private static func readPID(_ file: Int32) -> pid_t? {
        var buffer = [UInt8](repeating: 0, count: 16)
        let count = pread(file, &buffer, buffer.count, 0)
        guard count > 0, let pid = pid_t(String(decoding: buffer[0..<count], as: UTF8.self)), pid > 1 else { return nil }
        return pid
    }

    private static func isOrphanedHelper(_ pid: pid_t) -> Bool {
        var info = proc_bsdinfo()
        let size = Int32(MemoryLayout<proc_bsdinfo>.size)
        guard proc_pidinfo(pid, PROC_PIDTBSDINFO, 0, &info, size) == size,
              info.pbi_ppid == 1, info.pbi_uid == getuid() else { return false }
        var path = [CChar](repeating: 0, count: Int(MAXPATHLEN) * 4)
        guard proc_pidpath(pid, &path, UInt32(path.count)) > 0 else { return false }
        return URL(fileURLWithPath: String(cString: path)).lastPathComponent
            == Bundle.main.executableURL?.lastPathComponent
    }
}
