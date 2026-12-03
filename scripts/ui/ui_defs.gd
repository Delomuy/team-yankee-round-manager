class_name UIDefs
## The interface colours and sizes for GDScript: UIUtil and AppTheme are C# (csharp/ui/), and GDScript cannot read C#
## constants. The C# classes hold the same values; keep both in step.

# UIUtil
const INK := Color(0.07, 0.07, 0.07)
const GOOD := Color(0.10, 0.48, 0.15)
const BAD := Color(0.74, 0.10, 0.10)
const WARN := Color(0.70, 0.42, 0.0)
const MUTED := Color(0.33, 0.33, 0.33)   # grey secondary text on the parchment (counts, hints, "not saved yet")
## Fill colours of the three card categories (ARMORED, GROUND, AIR) used on tiles and in army summaries.
const CATEGORY_COLORS := [Color(0.37, 0.29, 0.20), Color(0.30, 0.35, 0.22), Color(0.22, 0.33, 0.43)]
const FORMATION_ITEM_ICON_W := 76

# AppTheme
const BROWN := Color(0.30, 0.235, 0.153)
const BROWN_LIGHT := Color(0.46, 0.37, 0.25)
const BROWN_HOVER := Color(0.40, 0.31, 0.20)
const RED := Color(0.745, 0.122, 0.141)
const EDGE := Color(0.39, 0.32, 0.24)
const FIELD := Color(1, 1, 1, 0.55)
const CLEAR := Color(0, 0, 0, 0)
