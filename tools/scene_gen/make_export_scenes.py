"""Writes the Import, export and print scenes of the C# copy: python tools/scene_gen/make_export_scenes.py scenes
(overwrites them). The export window and the windows it opens: print cards, review, front / back alignment, 3D print
tokens, one token large, model list, card import, new nation, flags and emblems. Lists that come from the data (armies,
nations, cards, emblems, the token cards, the found cards) are filled in by the windows' scripts."""
import sys
import scene_lib
from scene_lib import *

scene_lib.OUT = sys.argv[1]
WARN = "Color(0.7, 0.42, 0, 1)"


def wrapped(s, name, parent, text, width, color=INK, unique=False, extra=None):
    """UIUtil.wrap_label(UIUtil.label(text, color), width)."""
    p = {"custom_minimum_size": f"Vector2({width}, 0)", "autowrap_mode": "3"}
    p.update(extra or {})
    s.label(name, parent, text, color, unique=unique, extra=p)


def plain_check(s, name, parent, text, pressed=False, unique=True, extra=None):
    """UIUtil.check: a CheckBox without colour overrides."""
    p = {"layout_mode": "2"}
    if pressed:
        p["button_pressed"] = "true"
    if text:
        p["text"] = q(text)
    p.update(extra or {})
    s.add(name, "CheckBox", parent, p, unique)


def options(s, name, parent, items, unique=True, extra=None):
    p = {"layout_mode": "2"}
    if items:
        p["selected"] = "0"                      # a scene's OptionButton otherwise starts with nothing chosen
        p["item_count"] = str(len(items))
        for i, t in enumerate(items):
            p[f"popup/item_{i}/text"] = q(t)
            p[f"popup/item_{i}/id"] = str(i)
    p.update(extra or {})
    s.add(name, "OptionButton", parent, p, unique)


def narrow(width, extra=None):
    """UIUtil.narrow."""
    p = {"custom_minimum_size": f"Vector2({width}, 0)", "clip_text": "true", "fit_to_longest_item": "false"}
    p.update(extra or {})
    return p


def spin(s, name, parent, lo, hi, step, value, extra=None):
    """UIUtil.spin(min, max, value, step)."""
    p = {"layout_mode": "2", "min_value": f"{float(lo)}", "max_value": f"{float(hi)}", "step": f"{float(step)}",
         "value": f"{float(value)}"}
    p.update(extra or {})
    s.add(name, "SpinBox", parent, p, True)


def slider(s, name, parent, lo, hi, step, width):
    """The review / alignment windows' sliders."""
    s.add(name, "HSlider", parent, {"custom_minimum_size": f"Vector2({width}, 0)", "layout_mode": "2",
          "size_flags_vertical": "4", "min_value": f"{float(lo)}", "max_value": f"{float(hi)}", "step": f"{step}"}, True)


def timer(s, name):
    s.add(name, "Timer", ".", {"wait_time": "0.4", "one_shot": "true"}, True)


def gap(s, name, parent, w):
    s.add(name, "Control", parent, {"custom_minimum_size": f"Vector2({w}, 0)", "layout_mode": "2"})


def picture(s, name, parent, w, h, unique=True, extra=None):
    """A TextureRect that shows its picture whole and centred."""
    p = {"custom_minimum_size": f"Vector2({w}, {h})", "layout_mode": "2", "expand_mode": "1", "stretch_mode": "5"}
    p.update(extra or {})
    s.add(name, "TextureRect", parent, p, unique)


def box_style(s, sid, bg, border, border_w, radius, mh, mv, local=False):
    """The StyleBoxFlat AppTheme.box(bg, border, border_w, radius, margin_h, margin_v) makes."""
    p = {}
    if local:
        p["resource_local_to_scene"] = "true"
    p.update({"content_margin_left": f"{float(mh)}", "content_margin_top": f"{float(mv)}",
              "content_margin_right": f"{float(mh)}", "content_margin_bottom": f"{float(mv)}"})
    if bg:
        p["bg_color"] = bg
    if border_w:
        p.update({"border_width_left": str(border_w), "border_width_top": str(border_w),
                  "border_width_right": str(border_w), "border_width_bottom": str(border_w), "border_color": border})
    p.update({"corner_radius_top_left": str(radius), "corner_radius_top_right": str(radius),
              "corner_radius_bottom_right": str(radius), "corner_radius_bottom_left": str(radius)})
    s.sub.append(("StyleBoxFlat", sid, p))
    return f'SubResource("{sid}")'


# =================================================================== Import, export and print (ExportDialog)

WIDTH = 900


def export_row(s, name, parent, title, what, buttons):
    """ExportDialog._row: name and what it does on the left, up to two buttons (210 px) on the right."""
    s.paper_panel(name, parent, 6, 10, 3, 1, EDGE)
    s.box("Row", "HBoxContainer", f"{parent}/{name}", 8)
    row = f"{parent}/{name}/Row"
    s.box("Text", "VBoxContainer", row, 0, extra={"size_flags_horizontal": "3"})
    s.bold_label("Name", f"{row}/Text", title, 15)
    wrapped(s, "What", f"{row}/Text", what, WIDTH - 470, MUTED)
    for i in range(2 - len(buttons)):
        gap(s, f"Gap{i}", row, 210)                    # buttons line up in two columns
    for node, text in buttons:
        s.button(node, row, text, extra={"custom_minimum_size": "Vector2(210, 0)", "size_flags_vertical": "4"})


s = Scene("ExportDialog", "AcceptDialog", {"title": q("Import, export and print"), "ok_button_text": q("Close")},
          script="res://csharp/ui/cards/ExportDialog.cs")
s.box("Body", "VBoxContainer", ".", 8)
wrapped(s, "Intro", "Body", "Everything the program prints, saves as a file or reads from one. Saving asks where and under "
        "which name; reading says what the file holds and asks before changing anything.", WIDTH)
s.add("Tabs", "TabContainer", "Body", {"layout_mode": "2"}, True)
s.box("Print", "VBoxContainer", "Body/Tabs", 6)
export_row(s, "Cards", "Body/Tabs/Print", "Unit cards",
           "The cards of an army or a whole nation as an A4 PDF, 4 cards a page, front and back.",
           [("PrintCards", "Print cards...")])
export_row(s, "Tokens", "Body/Tabs/Print", "Game tokens",
           "Two-colour tokens (Bailed Out, Pinned Down ...) as files for a 3D printer.",
           [("PrintTokens", "3D print tokens...")])
s.box("Armies", "VBoxContainer", "Body/Tabs", 6)
s.box("ArmyRow", "HBoxContainer", "Body/Tabs/Armies", 8)
s.label("ArmyLabel", "Body/Tabs/Armies/ArmyRow", "Army")
options(s, "Army", "Body/Tabs/Armies/ArmyRow", [], extra=narrow(420, {
    "tooltip_text": q("The army whose cards are printed or whose models are listed")}))
export_row(s, "Models", "Body/Tabs/Armies", "Model list",
           "Every model of the army and how many of each, to copy or save as a text file.",
           [("ModelList", "Model list...")])
export_row(s, "SavedArmies", "Body/Tabs/Armies", "Saved armies",
           "Every army in the saved_army folder as one .zip file. Importing asks before replacing an army.",
           [("ExportArmies", "Export saved armies..."), ("ImportArmies", "Import saved armies...")])
export_row(s, "OneArmy", "Body/Tabs/Armies", "Export one army",
           "The army in the drop-down as one army file, under a name and description you choose for the file (the army "
           "keeps its own).", [("ExportArmyFile", "Export army file...")])
export_row(s, "OneSaved", "Body/Tabs/Armies", "One saved army",
           "Copy a saved army file (from another computer, a friend ...) into the saved_army folder.",
           [("ImportArmyFile", "Import army file...")])
s.box("CardsAndNations", "VBoxContainer", "Body/Tabs", 6)
export_row(s, "UnitData", "Body/Tabs/CardsAndNations", "Unit data",
           "Every unit file, your own cards, formations, added nations and weapons-per-model settings, as one .zip file.",
           [("ExportData", "Export unit data..."), ("ImportData", "Import unit data...")])
export_row(s, "Pictures", "Body/Tabs/CardsAndNations", "Card pictures",
           "Every card picture as one .zip file (pictures named after the card id, like TU102.png).",
           [("ExportImages", "Export card pictures..."), ("ImportImages", "Import card pictures...")])
export_row(s, "FowList", "Body/Tabs/CardsAndNations", "Cards from FowList",
           "Make cards from text copied from FowList's list view, for any nation.",
           [("ImportCards", "Import cards...")])
export_row(s, "Nations", "Body/Tabs/CardsAndNations", "Nations",
           "Add a nation that has no cards yet (its name, colour and file prefix).",
           [("NewNation", "New nation...")])
s.box("Folders", "VBoxContainer", "Body/Tabs", 6, unique=True)   # ProgramFolders.rows
wrapped(s, "Status", "Body", "", WIDTH, unique=True)
s.write("export_dialog.tscn")

# =================================================================== Print cards (CardPrintDialog)

s = Scene("CardPrintDialog", "ConfirmationDialog", {"title": q("Print cards"), "ok_button_text": q("Save PDF..."),
          "dialog_hide_on_ok": "false"}, script="res://csharp/ui/cards/CardPrintDialog.cs")
s.box("Body", "VBoxContainer", ".", 8, extra={"custom_minimum_size": "Vector2(760, 0)"})
wrapped(s, "Intro", "Body", "Cards on A4 pages, 11 x 8 cm, 4 a page, each with its front (stats and weapons) and its back "
        "(sizes, points and special rules). Untick the cards you do not want.", 760)
s.box("SourceRow", "HBoxContainer", "Body", 8)
s.label("SourceLabel", "Body/SourceRow", "Cards of")
options(s, "Source", "Body/SourceRow", [], extra=narrow(420))
s.box("TickRow", "HBoxContainer", "Body", 6)
s.button("TickAll", "Body/TickRow", "Tick all")
s.button("UntickAll", "Body/TickRow", "Untick all")
s.paper_panel("ListFrame", "Body", 6, 6, 4, 1, EDGE)
s.scroll("Scroll", "Body/ListFrame", {"custom_minimum_size": "Vector2(0, 260)"})
s.box("List", "VBoxContainer", "Body/ListFrame/Scroll", 2, unique=True, extra={"size_flags_horizontal": "3"})
plain_check(s, "Duplex", "Body", "Double-sided printing: every back is printed behind its front", True, extra={
    "tooltip_text": q("On: a page of 4 fronts, then a page of their 4 backs. Off: front and back side by side (2 cards a page).")})
s.box("FlipRow", "HBoxContainer", "Body", 8, unique=True)
s.label("FlipLabel", "Body/FlipRow", "The printer turns the sheet over its")
options(s, "Flip", "Body/FlipRow", ["Short edge (usual for landscape pages)", "Long edge"], extra={
    "tooltip_text": q("Choose the same in the printer's double-sided setting. If the backs come out swapped, use the other one.")})
s.box("AlignRow", "HBoxContainer", "Body", 8, unique=True)
s.button("Align", "Body/AlignRow", "Check front / back alignment...", extra={"tooltip_text": q(
    "See the fronts and backs of the first page laid over each other, and move the backs if your printer prints them a little off")})
s.label("AlignLabel", "Body/AlignRow", unique=True)
plain_check(s, "Every", "Body", "One card for every unit (a card taken twice is printed twice)")
plain_check(s, "Png", "Body", "Also save every page as an A4 PNG picture (print it at actual size)", extra={"tooltip_text": q(
    "Next to the PDF: '<name> page 1.png', '<name> page 2.png' ... at 254 dpi. Useful if the PDF does not print well.")})
s.bold_label("Summary", "Body", "", 14, unique=True)
s.note("Tip", "Body", "Print at actual size (100%, not 'fit to page').")
s.box("Row", "HBoxContainer", "Body", 8)
s.button("Review", "Body/Row", "Review cards one by one...", extra={"tooltip_text": q(
    "See every ticked card as it will be printed, change the size and place of its picture, or leave it out")})
s.button("Flags", "Body/Row", "Flags and emblems...")
s.button("OpenPdf", "Body/Row", "Open the PDF", extra={"visible": "false"})
wrapped(s, "Status", "Body", "", 760, unique=True)
s.write("card_print_dialog.tscn")

# =================================================================== Review the cards (CardReviewDialog)

s = Scene("CardReviewDialog", "AcceptDialog", {"title": q("Review the cards"), "ok_button_text": q("Done")},
          script="res://csharp/ui/cards/CardReviewDialog.cs")
timer(s, "SaveTimer")
s.box("Body", "VBoxContainer", ".", 8)
s.box("Top", "HBoxContainer", "Body", 8)
s.button("Prev", "Body/Top", "< Previous")
s.bold_label("Title", "Body/Top", "", 16, left=False, unique=True, extra={"size_flags_horizontal": "3", "clip_text": "true"})
s.button("Next", "Body/Top", "Next >")
s.add("Center", "CenterContainer", "Body", {"layout_mode": "2"})
s.add("Holder", "Control", "Body/Center", {"clip_contents": "true", "custom_minimum_size": "Vector2(660, 480)",
      "layout_mode": "2"}, True)                       # CardFace.SIZE x PREVIEW_SCALE
s.box("Ticks", "HBoxContainer", "Body", 16)
plain_check(s, "PrintTick", "Body/Ticks", "Print this card", True)
plain_check(s, "ShowBack", "Body/Ticks", "Show the back")
s.note("NoPicture", "Body/Ticks", "This card has no picture (attach one in Unit library > Cards).", unique=True)
s.add("Grid", "GridContainer", "Body", {"layout_mode": "2", "theme_override_constants/h_separation": "10", "columns": "3"})
for node, text, lo, hi, step in [("Size", "Picture size", 0.3, 2.0, 0.01), ("X", "Left / right", -600, 600, 1.0),
                                 ("Y", "Up / down", -300, 300, 1.0)]:
    s.label(node + "Label", "Body/Grid", text)
    slider(s, node, "Body/Grid", lo, hi, step, 420)
    s.label(node + "Value", "Body/Grid", unique=True, extra={"custom_minimum_size": "Vector2(70, 0)"})
s.box("Row", "HBoxContainer", "Body", 8)
s.button("Reset", "Body/Row", "Reset the picture")
s.note("Note", "Body/Row", "Changes are kept for this card and used every time it is printed.")
s.write("card_review_dialog.tscn")

# =================================================================== Check front / back alignment (CardAlignDialog)


def view_rect(s, name, parent, w, h, back):
    p = {"custom_minimum_size": f"Vector2({w}, {h})", "offset_right": f"{float(w)}",
         "offset_bottom": f"{float(h)}", "mouse_filter": "2", "expand_mode": "1", "stretch_mode": "0"}
    if back:
        p["modulate"] = "Color(1, 1, 1, 0.5)"
    s.add(name, "TextureRect", parent, p, True)


s = Scene("CardAlignDialog", "AcceptDialog", {"title": q("Check front / back alignment"), "ok_button_text": q("Done")},
          script="res://csharp/ui/cards/CardAlignDialog.cs")
timer(s, "SaveTimer")
s.box("Body", "VBoxContainer", ".", 8)
wrapped(s, "Note", "Body", "The first page of fronts with its page of backs laid over it at half strength, as you see them "
        "when you hold the printed sheet against the light. If your printer puts the backs a little to one side, move them "
        "the same amount the other way (a back printed 1 mm to the left needs 1 mm to the right).", 1300)
s.label("Status", "Body", unique=True)
s.box("Views", "HBoxContainer", "Body", 14)
s.paper_panel("PageFrame", "Body/Views", 4, 4, 4, 1, EDGE)
PAGE_W, PAGE_H = 772.2, 546                            # CardPrint.PAGE_MM x 10 x VIEW_SCALE (0.26)
s.add("PageBox", "Control", "Body/Views/PageFrame", {"custom_minimum_size": f"Vector2({PAGE_W}, {PAGE_H})", "layout_mode": "2"})
view_rect(s, "PageFront", "Body/Views/PageFrame/PageBox", PAGE_W, PAGE_H, False)
view_rect(s, "PageBack", "Body/Views/PageFrame/PageBox", PAGE_W, PAGE_H, True)
s.box("ZoomCol", "VBoxContainer", "Body/Views", 6)
s.bold_label("ZoomTitle", "Body/Views/ZoomCol", "A CARD CORNER, ENLARGED", 14, BROWN)
s.paper_panel("ZoomFrame", "Body/Views/ZoomCol", 4, 4, 4, 1, EDGE)
s.add("ZoomBox", "Control", "Body/Views/ZoomCol/ZoomFrame", {"clip_contents": "true",
      "custom_minimum_size": "Vector2(400, 300)", "layout_mode": "2"})     # ZOOM_MM x 10
view_rect(s, "ZoomFront", "Body/Views/ZoomCol/ZoomFrame/ZoomBox", 400, 300, False)
view_rect(s, "ZoomBack", "Body/Views/ZoomCol/ZoomFrame/ZoomBox", 400, 300, True)
s.note("ZoomNote", "Body/Views/ZoomCol", "10 pixels = 1 mm. The thin grey lines are the cut lines of the front and the back.",
       extra={"custom_minimum_size": "Vector2(360, 0)"})
s.add("Grid", "GridContainer", "Body", {"layout_mode": "2", "theme_override_constants/h_separation": "10", "columns": "3"})
for node, text in [("X", "Move the backs left / right"), ("Y", "Move the backs up / down")]:
    s.label(node + "Label", "Body/Grid", text)
    slider(s, node, "Body/Grid", -5, 5, 0.1, 520)        # SLIDER_MM
    s.label(node + "Value", "Body/Grid", unique=True, extra={"custom_minimum_size": "Vector2(150, 0)"})
s.box("Row", "HBoxContainer", "Body", 8)
s.button("NoShift", "Body/Row", "No shift (0 mm)")
s.note("Note", "Body/Row", "The shift is kept and used for every double-sided print.")
s.write("card_align_dialog.tscn")

# =================================================================== 3D print tokens (TokenPrintDialog)

s = Scene("TokenPrintDialog", "AcceptDialog", {"title": q("3D print tokens"), "ok_button_text": q("Save files..."),
          "dialog_hide_on_ok": "false"}, script="res://csharp/ui/cards/TokenPrintDialog.cs")
timer(s, "RefreshTimer")
s.scroll("Scroll", ".", {"custom_minimum_size": "Vector2(990, 640)"})
s.box("Body", "VBoxContainer", "Scroll", 10, unique=True)
wrapped(s, "Intro", "Scroll/Body", "Tokens for a 3D printer in two colours: the background in filament 1, the text and pictures "
        "in filament 2, set into the face so it is flat. Made for a 0.4 mm nozzle and 0.2 mm layers. Tick the tokens, set how "
        "many of each, then save the files under a name of your choice and open the .3mf file in Bambu Studio. The Leader "
        "token can carry a nation's emblem: its colours go on filaments 3 and 4 (4 filaments at most), or share filament 1 "
        "or 2.", 960)
s.flow("Tokens", "Scroll/Body", 10, 10, unique=True, extra={"custom_minimum_size": "Vector2(960, 0)"})   # token_card.tscn
s.flow("Options", "Scroll/Body", 14, extra={"custom_minimum_size": "Vector2(960, 0)"})
o = "Scroll/Body/Options"
s.box("SizeRow", "HBoxContainer", o, 4)
s.label("SizeLabel", f"{o}/SizeRow", "Size")
spin(s, "Scale", f"{o}/SizeRow", 50, 200, 5, 100, {"suffix": q("%"), "tooltip_text": q(
    "Size compared with the original tokens (100 % = round tokens 24 mm across)")})
s.box("ThicknessRow", "HBoxContainer", o, 4)
s.label("ThicknessLabel", f"{o}/ThicknessRow", "Thickness")
spin(s, "Thickness", f"{o}/ThicknessRow", 0.4, 3.0, 0.1, 0.6, {"suffix": q("mm")})          # TokenMesh.THICKNESS
s.box("DepthRow", "HBoxContainer", o, 4)
s.label("DepthLabel", f"{o}/DepthRow", "Second colour depth")
spin(s, "Depth", f"{o}/DepthRow", 0.1, 1.0, 0.1, 0.4, {"suffix": q("mm"), "tooltip_text": q(       # TokenMesh.COLOUR_DEPTH
    "How deep the second colour goes into the face (whole layers: 0.2 mm each)")})
plain_check(s, "FaceDown", o, "Coloured face on the plate (mirrored)", extra={"tooltip_text": q(
    "Prints the face against the build plate: smooth face, crisp letters. The drawing is mirrored so it reads right when "
    "turned over.")})
s.flow("Colours", "Scroll/Body", 10, extra={"custom_minimum_size": "Vector2(960, 0)"})
c = "Scroll/Body/Colours"
s.box("BackgroundRow", "HBoxContainer", c, 4)
s.label("BackgroundLabel", f"{c}/BackgroundRow", "Background")
options(s, "Background", f"{c}/BackgroundRow", ["Red", "Blue", "Own colour"], extra={"tooltip_text": q(
    "Background colour (filament 1); the text and pictures are white (filament 2). Pick any colour with the boxes beside it.")})
s.label("FilamentsLabel", c, "Filament colours")
for fil in range(1, 5):                                 # TokenEmblem.MAX_FILAMENTS
    s.box(f"Filament{fil}Row", "HBoxContainer", c, 4)
    s.label(f"Filament{fil}Label", f"{c}/Filament{fil}Row", str(fil))
    s.add(f"Filament{fil}", "ColorPickerButton", f"{c}/Filament{fil}Row", {"custom_minimum_size": "Vector2(44, 26)",
          "layout_mode": "2", "edit_alpha": "false"}, True)
s.label("Summary", "Scroll/Body", unique=True)
wrapped(s, "Status", "Scroll/Body", "", 960, unique=True)
s.write("token_print_dialog.tscn")

# one token's card: picture (TokenPreview), size, tick box, copies; the Leader also its emblem and emblem colours
s = Scene("TokenCard", "PanelContainer")
s.paper()
s.nodes[0][3].update({"script": 'ExtResource("paper")', "Radius": "6", "Border": "1", "MarginH": "6", "MarginV": "4",
                      "FrameColor": EDGE})
s.box("Col", "VBoxContainer", ".", 4)
s.ext_res("Script", "res://csharp/ui/cards/TokenPreview.cs", "preview")
s.add("Picture", "Control", "Col", {"layout_mode": "2", "script": 'ExtResource("preview")'}, True)
s.label("SizeMm", "Col", unique=True, extra={"horizontal_alignment": "1"})
plain_check(s, "Tick", "Col", "", True)
s.box("CopiesRow", "HBoxContainer", "Col", 4)
s.label("CopiesLabel", "Col/CopiesRow", "Copies")
s.add("Count", "SpinBox", "Col/CopiesRow", {"layout_mode": "2", "min_value": "1.0", "max_value": "60.0", "value": "1.0"}, True)
s.box("EmblemRow", "HBoxContainer", "Col", 4, unique=True, extra={"visible": "false"})
s.label("EmblemLabel", "Col/EmblemRow", "Emblem")
options(s, "Emblem", "Col/EmblemRow", ["None (star)"], extra=narrow(130, {"tooltip_text": q(
    "The nation's emblem (Flags and emblems in the Unit library), in at most 4 filaments in all")}))
s.box("EmblemRows", "VBoxContainer", "Col", 2, unique=True, extra={"visible": "false"})
s.write("token_card.tscn")

# one colour of the Leader's emblem: a swatch and its filament
s = Scene("TokenFilamentRow", "HBoxContainer", {"theme_override_constants/separation": "4"})
s.add("Swatch", "ColorRect", ".", {"custom_minimum_size": "Vector2(22, 22)", "layout_mode": "2"}, True)
options(s, "Filament", ".", [], extra=narrow(140))
s.write("token_filament_row.tscn")

# =================================================================== one token large (TokenViewDialog)

s = Scene("TokenViewDialog", "AcceptDialog", {"ok_button_text": q("Close")}, script="res://csharp/ui/cards/TokenViewDialog.cs")
s.box("Body", "VBoxContainer", ".", 8)
picture(s, "Picture", "Body", 620, 620, extra={"texture_filter": "2"})              # TokenViewDialog.SIDE
plain_check(s, "Mark", "Body", "Mark what the nozzle changes", extra={"tooltip_text": q(
    "Light blue: parts drawn in one colour that print in another (too thin to print, or widened to the narrowest line the "
    "nozzle makes)")})
wrapped(s, "Info", "Body", "Working out the printed look...", 620, unique=True)
s.write("token_view_dialog.tscn")

# =================================================================== Model list (ModelListDialog)

s = Scene("ModelListDialog", "AcceptDialog", {"title": q("Model list"), "ok_button_text": q("Close")},
          script="res://csharp/ui/cards/ModelListDialog.cs")
s.box("Body", "VBoxContainer", ".", 8)
s.add("Text", "TextEdit", "Body", {"custom_minimum_size": "Vector2(640, 460)", "layout_mode": "2",
      "theme_override_colors/font_readonly_color": INK, "editable": "false"}, True)
wrapped(s, "Status", "Body", "", 640, unique=True)
s.write("model_list_dialog.tscn")

# =================================================================== Import cards from text (CardImportDialog)

s = Scene("CardImportDialog", "ConfirmationDialog", {"title": q("Import cards from text"),
          "ok_button_text": q("Import ticked cards"), "dialog_hide_on_ok": "false"},
          script="res://csharp/ui/cards/CardImportDialog.cs")
field = box_style(s, "field", "Color(1, 1, 1, 0.55)", EDGE, 1, 4, 6, 4)              # AppTheme.box(FIELD, EDGE, 1, 4, 6, 4)
s.box("Body", "VBoxContainer", ".", 8, extra={"custom_minimum_size": "Vector2(1100, 0)"})
s.box("Top", "HBoxContainer", "Body", 8)
s.label("NationLabel", "Body/Top", "Nation of the cards:")
options(s, "Nation", "Body/Top", [], extra=narrow(220))
s.button("NewNation", "Body/Top", "New nation...")
s.add("Gap", "Control", "Body/Top", {"layout_mode": "2", "size_flags_horizontal": "3"})
s.button("LoadFile", "Body/Top", "Load text file...")
s.button("Read", "Body/Top", "Read the cards")
s.note("How", "Body", "Paste the cards as copied from FowList's list view: each card starts with 'Name ID' (e.g. "
       "'T-80 Tank Company TS138'), then its type line, the TACT. line with the moves, the sizes with '(N points)', "
       "the options, the weapon lines and the ratings (COURAGE 4+, SKILL 5+, IS HIT ON 3+, FRONT 2 ...). "
       "A transport is written '(TS126)' after its size line. data/ussr/ussr_units.txt is a complete example.",
       extra={"custom_minimum_size": "Vector2(1080, 0)"})   # a width before the first layout, or the window grows too tall
s.box("Main", "HBoxContainer", "Body", 10)
s.add("Text", "TextEdit", "Body/Main", {"custom_minimum_size": "Vector2(520, 380)", "layout_mode": "2",
      "theme_override_colors/font_color": INK, "theme_override_styles/normal": field, "placeholder_text": q(
          "T-80 Tank Company TS138\nTank Unit, ERA, Infra-Red (IR)\nTACT. \tTERR. DASH \tCROSS C. DASH \tROAD DASH \tCROSS\n"
          "14\"/35cm \t18\"/45cm \t28\"/70cm \t32\"/80cm \t2+\n    3x T-80 (22 points)\n...").replace("\t", "\\t")}, True)
s.box("Right", "VBoxContainer", "Body/Main", 6, extra={"size_flags_horizontal": "3"})
s.bold_label("FoundTitle", "Body/Main/Right", "CARDS FOUND", 15, BROWN)
s.scroll("Scroll", "Body/Main/Right", {"size_flags_vertical": "3"})
s.box("Inner", "VBoxContainer", "Body/Main/Right/Scroll", 6, extra={"size_flags_horizontal": "3"})
s.box("List", "VBoxContainer", "Body/Main/Right/Scroll/Inner", 2, unique=True)        # import_card_row.tscn
wrapped(s, "Warn", "Body/Main/Right/Scroll/Inner", "", 400, WARN, unique=True)
wrapped(s, "Status", "Body", "", 1080, BAD, unique=True)
s.write("card_import_dialog.tscn")

# one card found in the text: tick box, what it is, what importing it does
s = Scene("ImportCardRow", "HBoxContainer", {"theme_override_constants/separation": "6"})
plain_check(s, "Tick", ".", "", True)
s.label("Text", ".", unique=True, extra={"size_flags_horizontal": "3", "clip_text": "true"})
s.label("Fate", ".", unique=True, extra={"mouse_filter": "0"})
s.write("import_card_row.tscn")

# =================================================================== New nation (NationDialog)

s = Scene("NationDialog", "ConfirmationDialog", {"title": q("New nation"), "ok_button_text": q("Add nation"),
          "dialog_hide_on_ok": "false"}, script="res://csharp/ui/cards/NationDialog.cs")
s.box("Body", "VBoxContainer", ".", 8)
s.add("Grid", "GridContainer", "Body", {"layout_mode": "2", "theme_override_constants/h_separation": "10",
      "theme_override_constants/v_separation": "8", "columns": "2"})
s.label("NameLabel", "Body/Grid", "Name on the cards:")
s.add("NationName", "LineEdit", "Body/Grid", {"custom_minimum_size": "Vector2(260, 0)", "layout_mode": "2",
      "placeholder_text": q("French")}, True)
s.label("ShownLabel", "Body/Grid", "Shown as:")
s.add("ShownAs", "LineEdit", "Body/Grid", {"layout_mode": "2", "placeholder_text": q("France (empty = the name)")}, True)
s.label("PrefixLabel", "Body/Grid", "File prefix:")
s.add("Prefix", "LineEdit", "Body/Grid", {"layout_mode": "2", "placeholder_text": q("france")}, True)
s.label("ColourLabel", "Body/Grid", "Card colour:")
s.add("Colour", "ColorPickerButton", "Body/Grid", {"custom_minimum_size": "Vector2(120, 32)", "layout_mode": "2",
      "color": "Color(0.2901961, 0.3529412, 0.5411765, 1)", "edit_alpha": "false"}, True)        # #4a5a8a
s.note("Note", "Body", "The name is what the cards say in their 'nation' field (no spaces needed, e.g. WestGerman). Its "
       "files go in the folder data/<prefix>/: cards in <prefix>_custom_units.json, formations in "
       "<prefix>_formation_data.json.", extra={"custom_minimum_size": "Vector2(420, 0)"})
wrapped(s, "Status", "Body", "", 420, BAD, unique=True)
s.write("nation_dialog.tscn")

# =================================================================== Flags and emblems (FlagsEmblemsDialog)

s = Scene("FlagsEmblemsDialog", "AcceptDialog", {"title": q("Flags and emblems"), "ok_button_text": q("Close")},
          script="res://csharp/ui/cards/FlagsEmblemsDialog.cs")
s.box("Body", "VBoxContainer", ".", 10, extra={"custom_minimum_size": "Vector2(760, 0)"})
s.note("Note", "Body", "The flag fills the background of a nation's printed cards; an emblem is printed on both sides of "
       "the card name. A nation can have several emblems: the default one is used, and a card window ('Emblem when "
       "printed') can pick another one for that card. Pictures are kept in the assets folder.",
       extra={"custom_minimum_size": "Vector2(760, 0)"})
s.box("Top", "HBoxContainer", "Body", 8)
s.label("NationLabel", "Body/Top", "Nation")
options(s, "Nation", "Body/Top", [], extra=narrow(260))
s.bold_label("FlagTitle", "Body", "FLAG", 16, BROWN)
s.box("FlagRow", "HBoxContainer", "Body", 10)
s.paper_panel("FlagFrame", "Body/FlagRow", 6, 4, 4, 1, EDGE)
picture(s, "Flag", "Body/FlagRow/FlagFrame", 240, 140)
s.box("FlagButtons", "VBoxContainer", "Body/FlagRow", 6)
s.button("ChooseFlag", "Body/FlagRow/FlagButtons", "Choose flag...")
s.button("RemoveFlag", "Body/FlagRow/FlagButtons", "Remove flag")
s.note("FlagNote", "Body/FlagRow/FlagButtons", unique=True)
s.bold_label("EmblemsTitle", "Body", "EMBLEMS", 16, BROWN)
s.flow("Emblems", "Body", 10, 10, unique=True)                                        # emblem_tile.tscn
s.button("AddEmblems", "Body", "Add emblems...")
wrapped(s, "Status", "Body", "", 760, unique=True)
s.write("flags_emblems_dialog.tscn")

# one emblem of the nation: picture on the nation colour, name, Default, Remove
s = Scene("EmblemTile", "PanelContainer")
s.paper()
s.nodes[0][3].update({"script": 'ExtResource("paper")', "Radius": "6", "Border": "1", "MarginH": "6", "MarginV": "6",
                      "FrameColor": EDGE})
back = box_style(s, "back", None, None, 0, 8, 6, 6, local=True)           # bg_color = the nation colour (code)
s.box("Tile", "VBoxContainer", ".", 4)
s.add("Back", "PanelContainer", "Tile", {"layout_mode": "2", "theme_override_styles/panel": back}, True)
picture(s, "Picture", "Tile/Back", 90, 90)
s.bold_label("EmblemName", "Tile", "", 13, left=False, unique=True)
plain_check(s, "Default", "Tile", "Default")
s.button("Remove", "Tile", "Remove")
s.write("emblem_tile.tscn")
