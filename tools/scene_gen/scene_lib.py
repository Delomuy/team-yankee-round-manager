"""Helpers that write Godot .tscn files for the C# copy's scene generators (make_*_scenes.py)."""
import os

OUT = "."
INK = "Color(0.07, 0.07, 0.07, 1)"
BAD = "Color(0.74, 0.1, 0.1, 1)"
MUTED = "Color(0.33, 0.33, 0.33, 1)"
BROWN = "Color(0.3, 0.235, 0.153, 1)"
HEAD = "Color(0.3, 0.22, 0.12, 1)"
EDGE = "Color(0.39, 0.32, 0.24, 1)"
RED = "Color(0.745, 0.122, 0.141, 1)"
INK_KEYS_CHECK = ["font_color", "font_pressed_color", "font_hover_color", "font_hover_pressed_color", "font_focus_color"]
INK_KEYS_BUTTON = ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color"]


def q(s):
    # newlines as \n: Godot reads them back, and tools/lang_strings.py only finds one-line texts
    return '"' + s.replace('\\', '\\\\').replace('"', '\\"').replace('\n', '\\n') + '"'


class Scene:
    def __init__(self, name, root_type, root_props=None, script=None):
        self.ext = []        # (type, path, id)
        self.sub = []        # (type, id, props)
        self.nodes = []
        self.bold = False
        if script:
            self.ext_res("Script", script, "script")
        props = dict(root_props or {})
        if script:
            props = {"script": 'ExtResource("script")', **props}
        self.nodes.append((name, root_type, None, props, False, None))

    def ext_res(self, typ, path, rid):
        self.ext.append((typ, path, rid))
        return rid

    def paper(self):
        if not any(e[2] == "paper" for e in self.ext):
            self.ext_res("Script", "res://csharp/ui/PaperPanel.cs", "paper")

    def font(self):
        if not self.bold:
            self.sub.append(("FontVariation", "bold", {"variation_embolden": "0.9"}))
            self.bold = True
        return 'SubResource("bold")'

    def add(self, name, typ, parent, props=None, unique=False, instance=None):
        self.nodes.append((name, typ, parent, dict(props or {}), unique, instance))

    # ---- helpers for the controls the UIUtil functions make
    def label(self, name, parent, text="", color=INK, unique=False, extra=None):
        p = {"layout_mode": "2", "theme_override_colors/font_color": color}
        if text:
            p["text"] = q(text)
        p.update(extra or {})
        self.add(name, "Label", parent, p, unique)

    def bold_label(self, name, parent, text, size, color=INK, left=True, unique=False, extra=None):
        p = {"layout_mode": "2", "theme_override_colors/font_color": color, "theme_override_fonts/font": self.font(),
             "theme_override_font_sizes/font_size": str(size), "horizontal_alignment": "0" if left else "1"}
        if text:
            p["text"] = q(text)
        p.update(extra or {})
        self.add(name, "Label", parent, p, unique)

    def note(self, name, parent, text="", unique=False, extra=None):
        p = {"layout_mode": "2", "size_flags_horizontal": "3", "theme_override_colors/font_color": MUTED, "autowrap_mode": "3"}
        if text:
            p["text"] = q(text)
        p.update(extra or {})
        self.add(name, "Label", parent, p, unique)

    def button(self, name, parent, text, unique=True, extra=None):
        p = {"layout_mode": "2", "text": q(text)}
        p.update(extra or {})
        self.add(name, "Button", parent, p, unique)

    def check(self, name, parent, text, unique=True, extra=None):
        p = {"layout_mode": "2"}
        for k in INK_KEYS_CHECK:
            p["theme_override_colors/" + k] = INK
        p["text"] = q(text)
        p.update(extra or {})
        self.add(name, "CheckBox", parent, p, unique)

    def box(self, name, typ, parent, sep, unique=False, extra=None):
        p = {"layout_mode": "2", "theme_override_constants/separation": str(sep)}
        p.update(extra or {})
        self.add(name, typ, parent, p, unique)

    def flow(self, name, parent, h, v=None, unique=False, extra=None):
        p = {"layout_mode": "2", "theme_override_constants/h_separation": str(h)}
        if v is not None:
            p["theme_override_constants/v_separation"] = str(v)
        p.update(extra or {})
        self.add(name, "HFlowContainer", parent, p, unique)

    def paper_panel(self, name, parent, radius, mh, mv, border, color=None, unique=False, extra=None):
        self.paper()
        p = {"layout_mode": "2", "script": 'ExtResource("paper")', "Radius": str(radius), "Border": str(border),
             "MarginH": str(mh), "MarginV": str(mv)}
        if color:
            p["FrameColor"] = color
        p.update(extra or {})
        self.add(name, "PanelContainer", parent, p, unique)

    def rich(self, name, parent, min_h, unique=True, extra=None):
        p = {"custom_minimum_size": f"Vector2(0, {min_h})", "layout_mode": "2", "size_flags_horizontal": "3",
             "theme_override_colors/default_color": INK, "bbcode_enabled": "true"}
        p.update(extra or {})
        self.add(name, "RichTextLabel", parent, p, unique)

    def scroll(self, name, parent, extra=None):
        p = {"layout_mode": "2", "horizontal_scroll_mode": "0"}
        p.update(extra or {})
        self.add(name, "ScrollContainer", parent, p)

    def instance(self, name, parent, path, rid, unique=True, extra=None):
        if not any(e[2] == rid for e in self.ext):
            self.ext_res("PackedScene", path, rid)
        p = {"layout_mode": "2"}
        p.update(extra or {})
        self.add(name, None, parent, p, unique, rid)

    def write(self, file):
        lines = ["[gd_scene format=3]", ""]
        for typ, path, rid in self.ext:
            lines.append(f'[ext_resource type="{typ}" path="{path}" id="{rid}"]')
        if self.ext:
            lines.append("")
        for typ, sid, props in self.sub:
            lines.append(f'[sub_resource type="{typ}" id="{sid}"]')
            for k, v in props.items():
                lines.append(f"{k} = {v}")
            lines.append("")
        for name, typ, parent, props, unique, inst in self.nodes:
            head = f'[node name="{name}"'
            if typ and not inst:
                head += f' type="{typ}"'
            if parent is not None:
                head += f' parent="{parent}"'
            if inst:
                head += f' instance=ExtResource("{inst}")'
            lines.append(head + "]")
            if unique:
                lines.append("unique_name_in_owner = true")
            for k, v in props.items():
                lines.append(f"{k} = {v}")
            lines.append("")
        with open(os.path.join(globals()["OUT"], file), "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(lines))


def stylebox(scene, sid, bg, border):
    scene.sub.append(("StyleBoxFlat", sid, {
        "content_margin_left": "8.0", "content_margin_top": "3.0", "content_margin_right": "8.0", "content_margin_bottom": "3.0",
        "bg_color": bg, "border_width_left": "2", "border_width_top": "2", "border_width_right": "2", "border_width_bottom": "2",
        "border_color": border, "corner_radius_top_left": "4", "corner_radius_top_right": "4",
        "corner_radius_bottom_right": "4", "corner_radius_bottom_left": "4"}))


