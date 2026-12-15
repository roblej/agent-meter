import AppKit

@MainActor
enum StatusBarRenderer {
    private static let barHeight: CGFloat = 22.0
    private static let iconSize: CGFloat = 18.0
    private static let iconTextGap: CGFloat = 3.0
    private static let segmentGap: CGFloat = 10.0
    private static let dividerHeight: CGFloat = 12.0
    private static let horizontalPadding: CGFloat = 2.0

    private static let singleLineFont = NSFont.monospacedDigitSystemFont(ofSize: 13, weight: .medium)
    private static let stackedLabelFont = NSFont.monospacedDigitSystemFont(ofSize: 11.5, weight: .semibold)
    private static let stackedValueFont = NSFont.monospacedDigitSystemFont(ofSize: 11.5, weight: .bold)

    private struct Segment {
        let width: CGFloat
        let accessibilitySummary: String
        let draw: (_ originX: CGFloat) -> Void
    }

    static func applyCombined(
        providers: [AgentProvider],
        states: [AgentProvider: ProviderState],
        to button: NSStatusBarButton
    ) {
        let image = makeCombinedStatusImage(providers: providers, states: states)
        button.imagePosition = .imageOnly
        button.image = image
        button.title = ""
    }

    static func makeCombinedStatusImage(
        providers: [AgentProvider],
        states: [AgentProvider: ProviderState]
    ) -> NSImage {
        let segments = providers.map { provider in
            makeSegment(for: provider, state: states[provider] ?? ProviderState())
        }

        guard !segments.isEmpty else {
            let fallback = NSImage(size: NSSize(width: iconSize, height: barHeight))
            fallback.isTemplate = true
            return fallback
        }

        let contentWidth = segments.reduce(CGFloat(0)) { $0 + $1.width }
            + segmentGap * CGFloat(max(0, segments.count - 1))
        let totalWidth = ceil(horizontalPadding * 2 + contentWidth)

        let image = NSImage(size: NSSize(width: totalWidth, height: barHeight), flipped: true) { _ in
            var cursorX = horizontalPadding

            for (index, segment) in segments.enumerated() {
                if index > 0 {
                    let dividerX = floor(cursorX + segmentGap / 2.0) + 0.5
                    let dividerTop = (barHeight - dividerHeight) / 2.0
                    NSColor.labelColor.withAlphaComponent(0.25).setStroke()
                    let divider = NSBezierPath()
                    divider.lineWidth = 1.0
                    divider.move(to: NSPoint(x: dividerX, y: dividerTop))
                    divider.line(to: NSPoint(x: dividerX, y: dividerTop + dividerHeight))
                    divider.stroke()
                    cursorX += segmentGap
                }

                segment.draw(cursorX)
                cursorX += segment.width
            }

            return true
        }

        image.isTemplate = true
        image.accessibilityDescription = segments.map(\.accessibilitySummary).joined(separator: ", ")
        return image
    }

    private static func makeSegment(for provider: AgentProvider, state: ProviderState) -> Segment {
        switch provider {
        case .codex:
            let snapshot: CodexUsageSnapshot?
            if case .codex(let value) = state.snapshot {
                snapshot = value
            } else {
                snapshot = nil
            }
            if let snapshot,
               let stacked = snapshot.stackedReadout,
               stacked.count == 2 {
                return makeStackedSegment(provider: .codex, top: stacked[0], bottom: stacked[1])
            }
            let text = snapshot.map { "\($0.headlineRemainingPercent)%" }
            let summary = accessibilitySummary(
                name: provider.displayName,
                valueText: text,
                state: state,
                hasSnapshot: snapshot != nil
            )
            return makeStandardSegment(
                provider: .codex,
                text: text,
                symbolName: symbolName(for: state, hasSnapshot: snapshot != nil),
                summary: summary
            )

        case .claude:
            let snapshot: ClaudeUsageSnapshot?
            if case .claude(let value) = state.snapshot {
                snapshot = value
            } else {
                snapshot = nil
            }
            if let snapshot,
               let stacked = snapshot.stackedReadout,
               stacked.count == 2 {
                return makeStackedSegment(provider: .claude, top: stacked[0], bottom: stacked[1])
            }
            let text = snapshot.map { "\($0.headlineRemainingPercent)%" }
            let summary = accessibilitySummary(
                name: provider.displayName,
                valueText: text,
                state: state,
                hasSnapshot: snapshot != nil
            )
            return makeStandardSegment(
                provider: .claude,
                text: text,
                symbolName: symbolName(for: state, hasSnapshot: snapshot != nil),
                summary: summary
            )

        case .agy:
            let snapshot: AgyUsageSnapshot?
            if case .agy(let value) = state.snapshot {
                snapshot = value
            } else {
                snapshot = nil
            }

            if let snapshot,
               let fiveHour = snapshot.fiveHourRemainingPercent,
               let weekly = snapshot.weeklyRemainingPercent {
                return makeStackedSegment(
                    provider: .agy,
                    top: ("5h", fiveHour),
                    bottom: ("7d", weekly)
                )
            }

            let text: String?
            if let snapshot {
                if let fiveHour = snapshot.fiveHourRemainingPercent {
                    text = "5h \(fiveHour)%"
                } else {
                    text = "\(snapshot.headlineRemainingPercent)%"
                }
            } else {
                text = nil
            }
            let summary = accessibilitySummary(
                name: provider.displayName,
                valueText: text,
                state: state,
                hasSnapshot: snapshot != nil
            )
            return makeStandardSegment(
                provider: .agy,
                text: text,
                symbolName: symbolName(for: state, hasSnapshot: snapshot != nil),
                summary: summary
            )

        case .opencode:
            let snapshot: OpenCodeUsageSnapshot?
            if case .opencode(let value) = state.snapshot {
                snapshot = value
            } else {
                snapshot = nil
            }
            if let snapshot,
               let stacked = snapshot.stackedReadout,
               stacked.count == 2 {
                return makeStackedSegment(provider: .opencode, top: stacked[0], bottom: stacked[1])
            }
            let text = snapshot.map { "\($0.headlineRemainingPercent)%" }
            let summary = accessibilitySummary(
                name: provider.displayName,
                valueText: text,
                state: state,
                hasSnapshot: snapshot != nil
            )
            return makeStandardSegment(
                provider: .opencode,
                text: text,
                symbolName: symbolName(for: state, hasSnapshot: snapshot != nil),
                summary: summary
            )
        }
    }

    private static func makeStandardSegment(
        provider: AgentProvider,
        text: String?,
        symbolName: String?,
        summary: String
    ) -> Segment {
        let attributed: NSAttributedString? = text.map {
            NSAttributedString(
                string: $0,
                attributes: [
                    .font: singleLineFont,
                    .foregroundColor: NSColor.labelColor,
                ]
            )
        }

        let textWidth = attributed.map { ceil($0.size().width) } ?? 0
        let totalWidth = textWidth > 0 ? iconSize + iconTextGap + textWidth : iconSize

        let capHeight = singleLineFont.capHeight
        let topCapY = (barHeight - capHeight) / 2.0
        let textDrawY = topCapY - (singleLineFont.ascender - capHeight)

        return Segment(width: totalWidth, accessibilitySummary: summary) { originX in
            let iconCenterX = originX + iconSize / 2.0
            let iconCenterY = barHeight / 2.0

            if let symbolName {
                drawSymbol(named: symbolName, centerX: iconCenterX, centerY: iconCenterY)
            } else {
                switch provider {
                case .codex:
                    drawCodexBlossom(cx: iconCenterX, cy: iconCenterY)
                case .claude:
                    drawClaudeStarburst(cx: iconCenterX, cy: iconCenterY)
                case .agy:
                    NSColor.labelColor.setFill()
                    drawGeminiStar(cx: iconCenterX, cy: iconCenterY, outer: 7.4, inner: 1.75)
                case .opencode:
                    drawOpenCodeMark(cx: iconCenterX, cy: iconCenterY)
                }
            }

            if let attributed {
                attributed.draw(at: NSPoint(x: originX + iconSize + iconTextGap, y: textDrawY))
            }
        }
    }

    private static func makeStackedSegment(
        provider: AgentProvider,
        top: (label: String, remainingPercent: Int),
        bottom: (label: String, remainingPercent: Int)
    ) -> Segment {
        let starOuter: CGFloat = 9.5
        let starInner: CGFloat = 2.25
        let starCenterOffsetX: CGFloat = 9.5
        let textOffsetX: CGFloat = switch provider {
        case .agy:
            starCenterOffsetX + starOuter + 4.0
        case .codex, .claude, .opencode:
            iconSize + iconTextGap
        }

        let labelAttrs: [NSAttributedString.Key: Any] = [
            .font: stackedLabelFont,
            .foregroundColor: NSColor.labelColor.withAlphaComponent(0.85),
        ]
        let valueAttrs: [NSAttributedString.Key: Any] = [
            .font: stackedValueFont,
            .foregroundColor: NSColor.labelColor,
        ]

        let topLabel = NSAttributedString(string: top.label, attributes: labelAttrs)
        let bottomLabel = NSAttributedString(string: bottom.label, attributes: labelAttrs)
        let topValue = NSAttributedString(string: "\(top.remainingPercent)%", attributes: valueAttrs)
        let bottomValue = NSAttributedString(string: "\(bottom.remainingPercent)%", attributes: valueAttrs)

        let labelWidth = ceil(max(topLabel.size().width, bottomLabel.size().width))
        let valueWidth = ceil(max(topValue.size().width, bottomValue.size().width))
        let columnGap: CGFloat = 3.0
        let totalWidth = ceil(textOffsetX + labelWidth + columnGap + valueWidth)

        let capHeight = stackedValueFont.capHeight
        let lineGap: CGFloat = 1.8
        let totalTextHeight = capHeight * 2.0 + lineGap
        let topCapY = (barHeight - totalTextHeight) / 2.0
        let bottomCapY = topCapY + capHeight + lineGap
        let topOffset = stackedValueFont.ascender - capHeight
        let topDrawY = topCapY - topOffset
        let bottomDrawY = bottomCapY - topOffset

        return Segment(
            width: totalWidth,
            accessibilitySummary: "\(provider.displayName) \(top.label) \(top.remainingPercent)% \(bottom.label) \(bottom.remainingPercent)%"
        ) { originX in
            switch provider {
            case .codex:
                drawCodexBlossom(cx: originX + iconSize / 2.0, cy: barHeight / 2.0)
            case .claude:
                drawClaudeStarburst(cx: originX + iconSize / 2.0, cy: barHeight / 2.0)
            case .agy:
                NSColor.labelColor.setFill()
                drawGeminiStar(
                    cx: originX + starCenterOffsetX,
                    cy: barHeight / 2.0,
                    outer: starOuter,
                    inner: starInner
                )
            case .opencode:
                drawOpenCodeMark(cx: originX + iconSize / 2.0, cy: barHeight / 2.0)
            }

            let textStartX = originX + textOffsetX
            let valueRightX = textStartX + labelWidth + columnGap + valueWidth

            topLabel.draw(at: NSPoint(x: textStartX, y: topDrawY))
            topValue.draw(at: NSPoint(x: valueRightX - topValue.size().width, y: topDrawY))

            bottomLabel.draw(at: NSPoint(x: textStartX, y: bottomDrawY))
            bottomValue.draw(at: NSPoint(x: valueRightX - bottomValue.size().width, y: bottomDrawY))
        }
    }

    private static func symbolName(for state: ProviderState, hasSnapshot: Bool) -> String? {
        guard !hasSnapshot else { return nil }
        if state.isLoading {
            return "arrow.triangle.2.circlepath"
        }
        if state.errorMessage != nil {
            return "exclamationmark.circle"
        }
        return nil
    }

    private static func accessibilitySummary(
        name: String,
        valueText: String?,
        state: ProviderState,
        hasSnapshot: Bool
    ) -> String {
        if let valueText {
            return "\(name) \(valueText)"
        }
        if !hasSnapshot && state.isLoading {
            return "\(name) 불러오는 중"
        }
        if !hasSnapshot && state.errorMessage != nil {
            return "\(name) 오류"
        }
        return name
    }

    private static func drawSymbol(named name: String, centerX: CGFloat, centerY: CGFloat) {
        let config = NSImage.SymbolConfiguration(pointSize: 13.5, weight: .medium)
        guard let symbol = NSImage(systemSymbolName: name, accessibilityDescription: nil)?
            .withSymbolConfiguration(config) else { return }

        let targetMax: CGFloat = 16.0
        let rawSize = symbol.size
        let scale: CGFloat
        if rawSize.width > 0 && rawSize.height > 0 {
            scale = min(1.0, min(targetMax / rawSize.width, targetMax / rawSize.height))
        } else {
            scale = 1.0
        }
        let drawWidth = rawSize.width > 0 ? rawSize.width * scale : targetMax
        let drawHeight = rawSize.height > 0 ? rawSize.height * scale : targetMax
        let rect = NSRect(
            x: centerX - drawWidth / 2.0,
            y: centerY - drawHeight / 2.0,
            width: drawWidth,
            height: drawHeight
        )
        symbol.draw(
            in: rect,
            from: .zero,
            operation: .sourceOver,
            fraction: 1.0,
            respectFlipped: true,
            hints: nil
        )
    }

    private static func drawCodexBlossom(cx: CGFloat, cy: CGFloat) {
        NSColor.labelColor.setStroke()

        let radius: CGFloat = 2.85
        let sqrt3: CGFloat = sqrt(3)
        let apothem = 0.5 * radius
        let hexHalfSide = apothem / sqrt3
        let petalCenterX = (sqrt3 / 2) * radius
        let petalCenterY = 1.5 * radius

        for index in 0..<6 {
            NSGraphicsContext.saveGraphicsState()
            let transform = NSAffineTransform()
            transform.translateX(by: cx, yBy: cy)
            transform.scaleX(by: 1, yBy: -1)
            transform.rotate(byDegrees: CGFloat(index) * 60)
            transform.concat()

            let petal = NSBezierPath()
            petal.lineWidth = 1.35
            petal.lineCapStyle = .round
            petal.lineJoinStyle = .round

            petal.move(to: NSPoint(x: -hexHalfSide, y: apothem))
            petal.line(to: NSPoint(x: petalCenterX, y: apothem))
            petal.appendArc(
                withCenter: NSPoint(x: petalCenterX, y: petalCenterY),
                radius: radius,
                startAngle: -90,
                endAngle: 150,
                clockwise: false
            )
            petal.stroke()

            NSGraphicsContext.restoreGraphicsState()
        }
    }

    private static func drawClaudeStarburst(cx: CGFloat, cy: CGFloat) {
        NSColor.labelColor.setStroke()
        NSColor.labelColor.setFill()

        let rayCount = 12
        let angleOffset: CGFloat = .pi / 24

        for i in 0..<rayCount {
            let angle = angleOffset + (CGFloat(i) * (2 * .pi / CGFloat(rayCount)))
            let length: CGFloat = (i % 2 == 0) ? 7.3 : 5.9
            let ray = NSBezierPath()
            ray.lineWidth = (i % 2 == 0) ? 1.55 : 1.35
            ray.lineCapStyle = .round
            ray.move(to: NSPoint(x: cx, y: cy))
            ray.line(to: NSPoint(
                x: cx + cos(angle) * length,
                y: cy - sin(angle) * length
            ))
            ray.stroke()
        }

        let coreRadius: CGFloat = 2.35
        let core = NSBezierPath(ovalIn: NSRect(
            x: cx - coreRadius,
            y: cy - coreRadius,
            width: coreRadius * 2,
            height: coreRadius * 2
        ))
        core.fill()
    }

    private static func drawOpenCodeMark(cx: CGFloat, cy: CGFloat) {
        NSColor.labelColor.setStroke()
        NSColor.labelColor.setFill()

        let outerSize: CGFloat = 12.0
        let outerRect = NSRect(
            x: cx - outerSize / 2.0,
            y: cy - outerSize / 2.0,
            width: outerSize,
            height: outerSize
        )
        let outer = NSBezierPath(roundedRect: outerRect, xRadius: 2.0, yRadius: 2.0)
        outer.lineWidth = 1.4
        outer.stroke()

        let innerSize: CGFloat = 5.5
        let innerRect = NSRect(
            x: cx - innerSize / 2.0,
            y: cy - innerSize / 2.0,
            width: innerSize,
            height: innerSize
        )
        NSBezierPath(roundedRect: innerRect, xRadius: 0.6, yRadius: 0.6).fill()
    }

    private static func drawGeminiStar(cx: CGFloat, cy: CGFloat, outer: CGFloat, inner: CGFloat) {
        let star = NSBezierPath()
        star.move(to: NSPoint(x: cx, y: cy + outer))
        star.curve(
            to: NSPoint(x: cx + outer, y: cy),
            controlPoint1: NSPoint(x: cx + inner * 0.4, y: cy + inner * 1.4),
            controlPoint2: NSPoint(x: cx + inner * 1.4, y: cy + inner * 0.4)
        )
        star.curve(
            to: NSPoint(x: cx, y: cy - outer),
            controlPoint1: NSPoint(x: cx + inner * 1.4, y: cy - inner * 0.4),
            controlPoint2: NSPoint(x: cx + inner * 0.4, y: cy - inner * 1.4)
        )
        star.curve(
            to: NSPoint(x: cx - outer, y: cy),
            controlPoint1: NSPoint(x: cx - inner * 0.4, y: cy - inner * 1.4),
            controlPoint2: NSPoint(x: cx - inner * 1.4, y: cy - inner * 0.4)
        )
        star.curve(
            to: NSPoint(x: cx, y: cy + outer),
            controlPoint1: NSPoint(x: cx - inner * 1.4, y: cy + inner * 0.4),
            controlPoint2: NSPoint(x: cx - inner * 0.4, y: cy + inner * 1.4)
        )
        star.close()
        star.fill()
    }
}
