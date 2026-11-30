# Accessibility

I am legally blind, and I need tools that let me do what I need to do with the same ease as before. Accessibility and ease of use are the motivation for LazyVM.

## Priorities

LazyVM exists to make tools that are not very accessible usable by everyone.

## Contributor expectations

- Learn from real users. There are many excellent resources: watch people who use assistive technology review products, give tutorials and demonstrate different use cases.
- Check that your change works with a screen reader and by keyboard alone.

## Reporting accessibility issues

For now, [open an accessibility issue](https://github.com/downerboy/LazyVM/issues/new?template=accessibility.yml).

### Severity

Every accessibility issue gets the highest severity. A user must be able to use this product without exerting more effort than any other user. As a user myself, I find it disrespectful to report a problem and never receive a response or see it addressed.

### How we respond

An accessibility issue is addressed first, before any other work.

## Ownership and maintenance

I use a screen reader just to develop this project, so I feel these problems every day.

## Supported environments

LazyVM supports Windows.

## Known limitations

I cannot know the limitations unless they are brought to my attention. Everyone has different limitations, so please tell me about yours.

## Feedback and improvements

Open an issue.

## Findings of the accessibility pass (#502)

The automated checks run with the tests (`AccessibilityXamlTests`): every input
control has a name, every button has text or a name, tab order follows the
layout (no `TabIndex`), every window but the main one closes with Escape, and
the windows and styles take their colors from the theme tokens, which the
light, dark and High Contrast themes all define (High Contrast from system
colors only).

The checks below are done by hand. Record the date, the build and what was
found; each problem becomes its own issue.

### Narrator

Each window: every control has a name and, where it helps, help text; the
reading order follows the layout; changes are announced once.

  * Main window (the Dashboard): checked 2026-11-21 with Narrator on Windows,
    build 6.40.0. Narrator worked well; no problems found.
  * Log: checked 2026-11-21 with Narrator on Windows, build 6.40.0. Narrator
    worked well; no problems found.
  * VM window, build, build progress, checks, security findings, password,
    recovery keys, restore, removal, question, reason: checked 2026-11-21 with
    Narrator on Windows. Narrator worked well; no problems found.

### 200% text size and 400% zoom

Nothing cut off or overlapping, and no horizontal scrolling in a list.

  * Checked 2026-11-21 on screenshots of every window with sample data, laid
    out in 640 by 450 units (200%) and 320 by 225 units (400%), the size a
    1280 wide screen leaves at that zoom. It found two problems, now fixed
    (`ZoomLayoutTests` keep them fixed):
    * Main window: the list of VMs was squeezed to a sliver at 200%, and at
      400% the title broke one letter per line and the list was gone. The
      title now stays on one line, the buttons wrap under it, and the page
      scrolls.
    * VM window: the VM's name and state broke one letter per line beside the
      buttons, and the lower panels were cut off. The name stays on one line,
      the buttons wrap under it, and the window scrolls.
    * The other windows showed nothing cut off. The log and checks windows were
      captured before their lists loaded, so their lists are not yet checked.
    * This is a check with a test harness, not by hand at a real 200% or 400%
      setting; confirm in the app.
  * 2026-11-26 (#558): every window opens inside its screen's work area, and
    every window now scrolls when it is smaller than its content, so lists are
    not squeezed out of sight (`ScreenFitTests` and `ZoomLayoutTests`). Checked
    in the app at 300% on a 3840 by 2160 screen; the question, reason, delete
    and build progress windows were not opened.
  * 2026-11-26 (#563): every window opens maximized. The question, reason,
    password and delete pop-ups open at one size in the middle of the screen
    (`WindowOpeningTests`). Checked in the app at 300% on a 3840 by 2160
    screen: the main, host checks, VM, log, restore points, recovery keys,
    security findings and build windows opened maximized, and the password and
    delete pop-ups opened centered at the same size. The question, reason and
    build progress windows were not opened.
  * 2026-11-26 (#554): long text in a text box wraps instead of being cut off,
    and past four lines the box scrolls. The rows of the config template and
    phase lists wrap too (`TextCutOffTests`). In the app the VM, build,
    password, log and host checks windows showed no text cut off at the side.
    Long text was tried in the tests only, and the reason window was not
    opened.
  * 2026-11-26 (#553): information text can be selected and copied, and
    Ctrl+C copies a list's chosen row (`CopyTextTests`). Narrator reads that
    text as text, as before, and Tab passes over it. Checked in the app with
    UI Automation: the main and VM windows' text reads as text with its
    words, Tab skips it, Ctrl+A and Ctrl+C copied a help text, and Ctrl+C
    copied a row of the VM's details. Not yet checked with Narrator itself.
  * 2026-11-28 (#555): Close and Back buttons, new button places, keyboard
    shortcuts and hints. A hint is both the tooltip and the help text, in bold
    text at the windows' size and in the theme's colors
    (`HeaderAndShortcutTests`). Checked in the app, in the dark theme at 300%
    on a 3840 by 2160 screen, with UI Automation and screenshots: hints showed
    on keyboard focus; Tab went through the main window in order; Alt+C,
    Alt+N, Alt+S, Alt+L, F5, F8, Shift+F8 and Enter worked; Escape and Back
    returned to the opening window; Escape left the main window open, and its
    Close button closed it with other windows open. In a small main window Tab
    scrolled Build new VM into view, but the list's cells broke words in the
    middle (#574). F8 was tried with no VM needing attention. F1, and the
    build progress, restore, recovery keys, password and log windows' hints,
    were not checked, nor were the light and High Contrast themes. Not yet
    checked with Narrator itself.
  * 2026-11-28 (#572): in the light theme the focus outline could not be seen
    on the header bar's buttons, or on the list's selected cell: both were the
    outline's own navy. The outline now has two rings, navy and yellow, so one
    stands out on every background (`AccessibilityXamlTests`, at least 3 to 1).
    Checked in the app in the light and dark themes at 300% on a 3840 by 2160
    screen, with UI Automation and screenshots: the outline showed on header
    buttons, on a selected cell and on a row of the host checks; Tab went in
    the same order; in a small main window Tab scrolled the focused cell into
    view. High Contrast and Narrator itself were not checked.
  * 2026-11-29 (#574): in a small main window the list's cells broke words, and
    its headings were cut off. A list under 600 units wide now shows one column,
    which stacks each VM's values, and headings wrap between words, so words
    stay whole with no sideways scrolling (`NarrowListTests`). Checked in the
    app in the dark theme at 300% on a 3840 by 2160 screen, with UI Automation
    and screenshots, with one VM: words were whole at 1100 and 960 pixels wide;
    Tab went in order; focus stayed on the VM's row when the window was widened
    and narrowed; Ctrl+C copied the same four values at both widths; Enter
    opened the VM's window and Escape returned to the row. F8 was not pressed, since no
    VM needed attention: the tests check that it targets the column shown, and
    resizing, which uses the same focusing code, moved focus correctly. A row taller than the list
    scrolls with the mouse or scroll bar; the keyboard may not reach all of it
    (#579). The light and High Contrast themes and Narrator itself were not
    checked.
  * 2026-11-30 (#579): the keyboard could not reach the end of a row taller
    than the list. Page Down and Page Up now scroll through such a row a
    screenful at a time, including when the window itself scrolls, and go on
    to the next row only once its end or start is on screen; the arrow keys
    still go from row to row, so Narrator reads a row on every press. The
    narrow cell's hint names the Page keys. Checked by `NarrowListTests` only:
    no VM can be made on the development machine, so no row that tall could
    be shown in the app.

### High Contrast

Everything uses system colors, and no state is shown by color alone.

  * Checked 2026-11-21 on screenshots of every window with sample data, taken
    with Windows High Contrast switched on. Everything takes its colors from
    the system, every button and list shows its border, and a disabled
    button is shown in the system's disabled color with its text unchanged.
    A VM that needs attention shows a diamond and the words "Needs
    attention", not a color alone. No problems found.
