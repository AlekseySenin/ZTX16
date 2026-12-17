# ZTX16 — Font and Text

This document describes the Font system and the Font Editor. Section 8 lists the questions that are still open: an
open question is not a requirement, and the implementation must not quietly answer it.

## 1. Goals

- Several character sets without a fixed platform-wide extended table for every language.
- A stable ASCII-compatible range, plus a range each font defines for itself.
- Text stays Unicode text; fonts decide how to draw it.
- A Font Editor to draw glyphs, manage the glyph set, see the tilemap and preview text.

## 2. Glyph slots and the Unicode mapping

### 2.1 Slots

Every Font has 256 Glyph Slots:

| Slots | Meaning |
|---|---|
| `0–127` | Fixed ASCII-compatible range |
| `128–255` | Custom Glyph Slots; the font chooses what they mean |

The meaning of slots `0–127` is fixed by the platform. A font cannot redefine them.

Slots `128–255` have no platform-wide meaning. A font may use them for any characters a project needs: Ukrainian or
other Cyrillic letters, Hiragana and Katakana, selected Kanji, Georgian, symbols. The same slot may stand for
different characters in different fonts.

### 2.2 Per-font Unicode mapping

Each Font owns the mapping from Unicode characters to its custom slots:

`Unicode character → Glyph Slot → glyph graphics`

One font may map slot `128` to `А`, another font may map slot `128` to `あ`. The mapping is stored in the font, so the
font describes itself when it moves between projects or machines. It belongs neither to the Input System nor to a
platform-wide code page.

A custom slot may be left unmapped. Two slots of one font may not map the same character.

### 2.3 Text is Unicode

Text is Unicode text, never a sequence of slot numbers. The renderer reads text as code points: UTF-8 bytes and
UTF-16 surrogate halves are not characters, so a character outside the 16-bit range counts as one character. Each code
point is looked up in the font used for rendering: ASCII goes to slots `0–127`, other characters to the custom slot the
font maps them to.

So the same text can be drawn with different fonts, and changing a font's mapping does not require rewriting text.

Unicode normalization, combining marks and grapheme clusters are not specified (section 8). There is no text-shaping
system.

### 2.4 Fallback fonts: one font per alphabet

128 custom slots hold one alphabet (the Ukrainian one needs 67), not several. A font may therefore name a **fallback**
font: a character it does not map is looked up there, then in that font's fallback, and so on (at most 8 fonts; a loop
ends the chain). The glyph is drawn from the font that maps it, with that font's own glyph size, tilemap and advance;
the line height is the first font's.

```
latin (ASCII)  ->  cyrillic (А…Я, а…я, Ґ Є І Ї, №)  ->  kana (あ…, ア…)  ->  ...
```

Adding an alphabet is adding one font at the end of a chain; the fonts before it do not change. The AI app (F10)
draws its chat with such a chain (`apps/Assistant/fonts`: `latin` → `cyrillic`). A fallback that names a font the
cartridge does not have is ignored.

### 2.5 Input is a separate system

- The Input System decides which character a key or input method produces.
- The Font decides which glyph draws a Unicode character.
- Physical key positions are never inferred from glyph slots.

A keyboard layout may produce a Cyrillic letter; the font then looks that letter up in its own mapping. Keyboard layout
behaviour does not belong in the Font: it is a separate Layout resource of the Input System (`07_Input.md`). The Font
Editor only offers a menu that writes the layout file named after the font.

### 2.6 Missing glyphs

The policy for a character no font of the chain maps is **open** (section 8).

Interim behaviour, kept from before the mapping existed: the renderer draws the font's `?` glyph. It is one constant in
the renderer (`TextRenderer.MissingSlot`), so a decided policy changes only that place. The Font Editor's preview marks
such characters with a red underline.

## 3. Font resource

A Font contains:

- the name of the Tilemap that holds its glyph bitmaps;
- a common Glyph size in Tiles (1..8 × 1..8 Tiles of 4×4 pixels, e.g. 2×2 for 8×8 pixels);
- Line Height in pixels;
- for each of the 256 slots: the tile of its glyph (or none) and its Advance X in pixels;
- for each custom slot `128–255`: the Unicode character it draws (or none).
- optionally, the name of its fallback font (section 2.4).

Glyph bitmaps use the Tilemap model; there is no separate bitmap format. A glyph is the region of the Font's Tilemap,
of the common Glyph size, whose lower-left tile is the slot's tile. Several slots may use the same glyph. Unused slots
have no glyph.

Advance X is independent of the bitmap width, so fonts can be monospaced or proportional. Line Height is independent
of the glyph height. Baselines and advanced typography are outside the base model.

### 3.1 Project file (`fonts/<name>.font`)

```json
{
  "tilemap": "pixel",
  "glyphWidth": 2, "glyphHeight": 2,
  "lineHeight": 9, "advance": 8,
  "ranges": [ { "first": 32, "last": 126, "tile": 3968 } ],
  "characters": [
    { "char": "i", "advance": 4 },
    { "code": 128, "unicode": "А", "tile": 40 },
    { "code": 129, "unicode": "Б", "tile": 42 }
  ]
}
```

- `fallback` (optional): the name of the font that draws the characters this one does not map (section 2.4).
- `ranges` place consecutive slots on the sheet, left to right from `tile`, wrapping to the next glyph row below.
- `characters` set one slot: `char` (an ASCII character) or `code` (the slot number), then `tile`, `advance` and, for
  custom slots only, `unicode` (exactly one character, written as itself).
- The build rejects: `unicode` on an ASCII slot, an ASCII character in `unicode`, one character on two slots, a glyph
  that does not fit the tilemap.
- In a cartridge, the Unicode table follows the per-slot data. Font data built before the table existed still loads
  (no custom slot is mapped). The fallback name comes last; older data has none.

## 4. Glyph colour

Glyphs are one-colour shapes: any non-zero tilemap pixel is part of the glyph. The font stores no display colours.
The Text Renderer draws visible glyph pixels in the ColorIndex it is given.

## 5. Text commands

The text stream has two control commands, embedded in the text:

- New Line (`\n`);
- Set Color (`\u0001` followed by one character whose code is the ColorIndex).

There is no Reset Color command. Space and Tab are ordinary characters (slots 32 and 9) with their own advances.

## 6. Rendering

Text renders into a Graphics Layer, in three modes:

1. unbounded;
2. width-constrained;
3. rectangle-constrained: the first line sits at the top of the box, and rendering stops at the first line that would
   cross the bottom edge.

`WordWrap` is a Boolean renderer property. With it, a word that does not fit starts a new line (words are separated by
Space and Tab), spaces at the start of a wrapped line are dropped, and a word longer than the width is split.

Text uses the normal Graphics coordinates: the given point is the lower-left corner of the first line, and following
lines go down by Line Height.

The built-in system font has 8×8 glyphs for ASCII 32..126 and maps no custom slots.

## 7. Font Editor (F6)

A system app (`apps/Font`). It edits one font of a project at a time.

Layout (the user's mockup, adapted to 384×256):

| Area | What it does |
|---|---|
| Top bar | NEW, OPEN, SAVE, SAVE AS, IMPORT, EXPORT; the font name (`*` when unsaved); the glyph size (shown only); the line height |
| Glyph canvas (upper left) | The selected slot's glyph, zoomed to fit, with a pixel grid (tile edges brighter) and the advance as a green line |
| Properties row | Advance (− / + or the wheel); the slot's character: ASCII slots show it, custom slots show `U+XXXX` (click, then type the character; right click unmaps); KEY: the key that types the character with the alternative layout; INK and PAPER: the colours every glyph on the screen (canvas, list, tilemap, preview) is shown in, the ink also the brush's |
| Tool strip | Picture buttons: brush, eraser, fill, pipette, select; flip left-right, flip up-down; copy; paste |
| CHOOSE GLYPH bar | Above the list: the button, and the selected slot's glyph number (`G33`; `+2` when two more slots share it) |
| Glyph list (lower left) | Tab, ASCII 32..126, then slots 128..255: glyph picture, slot number, name (the character, `U+XXXX` or UNMAPPED), glyph number or NO GLYPH |
| Tilemap (right) | The font's tilemap with its own scroll bar; the selected glyph is framed |
| Text preview (lower right) | Click and type: a click puts the caret, Backspace / Delete erase, arrows / Home / End move the caret, Enter makes a new line, the wheel scrolls and the view follows the caret; the text is laid out as the renderer does (advances, line height, word wrap) in one colour; X1 / X2 size; characters the font does not map are counted and underlined red. It starts with "The quick brown fox jumps over the lazy dog. SPHINX OF BLACK QUARTZ JUDGE MY VOW. 0123456789" |
| Status bar (bottom) | The explanation of the control under the mouse, messages, or the keys |

**Glyph numbers.** Glyph cells are counted from the top-left corner of the tilemap, left to right, then down
(`64 / glyph width` cells to a row). NEW and IMPORT put ASCII 32..126 into cells 0..94, so glyph 33 is `A`. A glyph
placed with Shift on any tile is not on a cell: the list shows its tile instead (`T3842`).

How it works:

- **The glyph size is chosen only when a font is made**: the name window of NEW, IMPORT and SAVE AS has the glyph
  width and height in tiles (with the size in pixels). The top bar only shows it. Line height stays editable.
- NEW makes `fonts/<name>.font` with its own tilemap `tilemaps/<name>.png`. ASCII 32..126 get the built-in 8×8 glyphs,
  each in the top-left corner of its cell (cut if the cell is smaller). Line height = glyph height + 1, advance = glyph
  width. Custom slots start empty and unmapped. Glyphs that do not fit on the tilemap are left out (the status says how
  many fit).
- IMPORT makes a new font from a PNG glyph sheet: the file (host dialog), then the name window. The sheet becomes the
  new font's tilemap from its top-left corner (colours mapped to the palette; the sheet's most common colour is the
  background and becomes empty), and ASCII 32..126 take the glyph cells in order.
- OPEN lists the fonts of every project. `EDIT name.font` in the Console opens a font directly.
- SAVE writes the font and its tilemap (with the project's `palettes/default.pal`). SAVE AS writes the font under a new
  name with the size chosen in the window, keeping the same tilemap; a size at which a glyph would no longer fit is
  refused. EXPORT writes the tilemap as a PNG.
- **CHOOSE GLYPH** gives the selected slot any glyph, also one other slots use (so one glyph can serve several
  characters): type the glyph number and Enter, or click the glyph on the tilemap (Shift: any tile). Esc cancels.
- Tilemap: a click selects the slot whose glyph is there; a right click moves the selected slot's glyph to the glyph
  cell under the mouse (with Shift, any tile). A slot without a glyph has a GIVE IT A PLACE button: the next empty
  glyph-sized place on the tilemap.
- Brush: left draws in the ink colour, right erases. Fill: left fills with ink, right with nothing. The pipette takes
  the ink from the glyph. The select tool drags a rectangle; flip, copy and Delete use the selection or else the whole
  glyph; paste goes to the selection's corner or the glyph's.
- Editing a glyph that several slots share changes it for all of them (the canvas says so).
- A custom slot's character: click the field and type it. If another slot already had that character, it moves here
  (the status line says from where). ASCII characters cannot be mapped to custom slots.
- **KEY** (the alternative keyboard layout): the field shows the key that types the slot's character (`U`, `S+U` with
  Shift, `A+U` with Right Alt, `AS+U` with both) or KEY. A click opens a keyboard window: tabs PLAIN, SHIFT, R.ALT,
  R.ALT+SHIFT and the keys with the characters they type on that level (drawn in the font). Click a key (or press it;
  holding Shift / Right Alt picks the level) to put the character there; a right click clears a key; a character is on
  one key only. SAVE writes the layout as `layouts/<font>.layout` (none when empty), and the editor uses it at once:
  Left Alt + Shift switches it on (the preview shows ALT). Undo covers the layout too.
- Keys: B E F I S tools, H / V flip, Delete clears, Ctrl+C / Ctrl+V, Ctrl+Z / Ctrl+Y undo and redo (30 steps, glyph
  pixels and font settings), Ctrl+S save, Ctrl+N new, Ctrl+O open, Up / Down / PgUp / PgDn / Home / End move through the
  list, Esc clears the selection, then leaves.

Platform side: the authoring syscalls `fonts.load`, `fonts.save` (checked as the build checks), `fonts.tilemap`,
`fonts.error` and `fonts.system_glyphs` (SDK class `Fonts`), with the font as one flat integer array (`FontCodec`).

## 8. Open questions

These are design questions for a later pass, not implementation tasks:

1. **Missing glyphs:** the required fallback (now: the `?` glyph, as an interim).
2. **Glyph sizes:** must all glyphs keep one size (as now), or may each glyph have its own?
3. **Tilemap sharing:** should a font always own its tilemap (NEW makes one), or may it share a tilemap with other
   graphics (the format allows it)?
4. **Glyph names:** is a separate descriptive name needed besides the character?
5. **Duplicate mappings:** may several Unicode characters use one slot? (Now: one character per slot, one slot per
   character; several slots may share one glyph.)
6. **Preview:** more settings than size (spacing, colours, wrapping width)?
7. **Glyph list:** ordering and filtering (by mapped / unmapped / without glyph)?
8. **Import / export:** other formats (BDF, a glyph sheet with a mapping) besides the tilemap PNG?
9. **Normalization:** is NFC required, and how are combining marks handled?

## 9. Non-goals

- Keyboard layouts inside the font (a layout is a separate Input resource, see 2.5).
- A universal extended character table for slots `128–255`.
- Storing ordinary text as slot numbers.
- Text shaping or a typography engine.
