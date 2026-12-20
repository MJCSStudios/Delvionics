# Accessibility

## Keyboard and screen readers

The phone/tablet dashboard uses native buttons and labeled fields. Use Tab and Shift+Tab to move, Enter or Space to activate controls, and Escape or Done to close dialogs. Dialogs have accessible names and return focus to their opener when possible. Navigation and editor rebuilds retain keyboard focus.

The mobile editor's bottom panel is a named modal region: Tab stays inside it, Escape closes it, and background controls are inactive while it is open. Tile position can be changed with Earlier and Later instead of dragging. Width, accent and icon choices expose their selected state. The icon picker and editor controls have targets of at least 44 by 44 CSS pixels.

Toggle actions expose on/off state through aria-pressed only when telemetry provides a Boolean state. One-shot actions remain ordinary buttons. Selected screens expose aria-current. Decorative action icons are hidden from the accessibility tree.

A polite status region announces connection transitions and changes in important warnings. Continuous speed, FPS and other telemetry values are not live announcements. Low or critical fuel, hull and shield warnings are announced when their severity changes rather than on every value update. A lost connection is not announced as warnings cleared.

In the Windows tray, custom text exposes its current accessible name, section tabs expose their selected state, and Left/Right/Home/End navigate the section tabs. Important status messages notify accessibility clients without announcing every reading.

## Text, contrast and motion

The browser uses relative text sizes, supports browser zoom and larger default fonts, and provides a forced-colors stylesheet. Reduced-motion preferences disable interface animations and button scaling.

The tray reads Windows Settings → Accessibility → Text size, scales its text and layout together, and scrolls long pages. The window's scale is capped to the available screen width. Windows Contrast themes use system colors for text, surfaces and controls. System setting-change notifications refresh the main window; reopen any existing secondary dialog if its appearance has not refreshed. Delvionics never changes Windows accessibility settings itself.

## Validation

Automated checks exercise named dialogs, keyboard focus return, navigation focus, mobile panel focus containment, selected states, touch targets, forced-colors media, reduced-motion media, 200% browser text at a 320 CSS-pixel viewport, and tray layouts at 125%, 150% and 200% text scale. They also check the accessible names and selected states exposed by custom tray controls.

Before a release, manually check Narrator or NVDA on Windows, VoiceOver on iOS, and TalkBack on Android. Confirm the reading order, announcements, pairing, layout editing and certificate instructions. Also check Windows Contrast themes and text size on a real monitor. Automated DOM and accessibility-object assertions are not a screen-reader compatibility certification.
