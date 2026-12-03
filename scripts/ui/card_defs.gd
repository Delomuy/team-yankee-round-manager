class_name CardDefs
## Constants of the card screens, printing and token classes for GDScript: those classes are C# (csharp/ui/cards/,
## csharp/Token*.cs) and GDScript cannot read C# constants. The C# classes hold the same values; keep both in step.

# CardBrowser
const TILE_SIZE := Vector2(220, 310)
# CardFace / CardPrint
const FACE_SIZE := Vector2(1100, 800)       # CardFace.SIZE: 110 x 80 mm at 10 px/mm
const FACE_BLEED := 25.0                    # CardFace.BLEED: px the flag is drawn past the cut line
const PAGE_MM := Vector2(297.0, 210.0)      # CardPrint.PAGE_MM: A4 landscape
const BLEED_MM := 2.5                       # CardPrint.BLEED_MM
# UnitEditor.Mode
enum EditorMode { NEW, EDIT, COPY }
# LibrarySection
const TAB_CARDS := 0
const TAB_FORMATIONS := 1
# ExportDialog
const DATA_GROUP := &"data_listeners"
# TokenPrintDialog
const TOKEN_CARD_SIDE := 150.0
# TokenDesigns.TOKENS: id, name on the dialog, copies on the token sheet
const TOKENS := [
	{"id": "ranged_in", "name": "Ranged In", "count": 1},
	{"id": "foxholes", "name": "Foxholes", "count": 2},
	{"id": "bailed_out", "name": "Bailed Out", "count": 4},
	{"id": "pinned_down", "name": "Pinned Down", "count": 2},
	{"id": "bogged_down", "name": "Bogged Down", "count": 4},
	{"id": "gone_to_ground", "name": "Gone to Ground", "count": 2},
	{"id": "minefield", "name": "Minefield", "count": 3},
	{"id": "anti_aircraft", "name": "Anti-aircraft", "count": 4},
	{"id": "hq", "name": "HQ", "count": 2},
	{"id": "leader", "name": "Leader", "count": 4},
	{"id": "move", "name": "Move", "count": 6},
]
# TokenEmblem
const MAX_FILAMENTS := 4
const BACKGROUND_COLOUR := Color(0.72, 0.12, 0.10)    # red
const BLUE_BACKGROUND := Color(0.06, 0.20, 0.55)
const TEXT_COLOUR := Color(0.96, 0.96, 0.94)          # white
# TokenMesh
const THICKNESS := 0.6
const COLOUR_DEPTH := 0.4
const OUT_NAME := "TY tokens"
const OUT_3MF := OUT_NAME + ".3mf"
const OUT_STL_DIR := OUT_NAME + " STL"
const OUT_README := OUT_NAME + " - how to print.txt"
