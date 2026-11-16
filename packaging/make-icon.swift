// 生成一个简单的原创图标：圆角方块 + 存档卡带轮廓 + “PK” 字样
import AppKit
let size: CGFloat = 1024
let img = NSImage(size: NSSize(width: size, height: size))
img.lockFocus()
let rect = NSRect(x: 80, y: 80, width: size - 160, height: size - 160)
let bg = NSBezierPath(roundedRect: rect, xRadius: 190, yRadius: 190)
NSGradient(starting: NSColor(calibratedRed: 0.16, green: 0.45, blue: 0.95, alpha: 1),
           ending: NSColor(calibratedRed: 0.42, green: 0.22, blue: 0.85, alpha: 1))!.draw(in: bg, angle: -60)
// 卡带
let cart = NSBezierPath(roundedRect: NSRect(x: 290, y: 250, width: 444, height: 520), xRadius: 40, yRadius: 40)
NSColor(white: 1, alpha: 0.95).setFill(); cart.fill()
let label = NSBezierPath(roundedRect: NSRect(x: 340, y: 430, width: 344, height: 280), xRadius: 24, yRadius: 24)
NSColor(calibratedRed: 0.16, green: 0.45, blue: 0.95, alpha: 1).setFill(); label.fill()
for i in 0..<5 {
    let pin = NSRect(x: 345 + CGFloat(i) * 70, y: 270, width: 40, height: 90)
    NSColor(calibratedRed: 0.95, green: 0.72, blue: 0.15, alpha: 1).setFill()
    NSBezierPath(roundedRect: pin, xRadius: 8, yRadius: 8).fill()
}
let text = "PK" as NSString
let attrs: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 190, weight: .heavy), .foregroundColor: NSColor.white]
let ts = text.size(withAttributes: attrs)
text.draw(at: NSPoint(x: (size - ts.width) / 2, y: 570 - ts.height / 2), withAttributes: attrs)
img.unlockFocus()
let tiff = img.tiffRepresentation!
let rep = NSBitmapImageRep(data: tiff)!
try! rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: CommandLine.arguments[1]))
