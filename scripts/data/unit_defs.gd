class_name UnitDefs
## Constants and enums of the card and model classes, which are C# (csharp/data/): GDScript cannot read C# constants
## or enums, so they live here. The C# code uses the same numbers.

enum Category { ARMORED, GROUND, AIR }          # UnitData.category
enum Status { OK, BAILED_OUT, DESTROYED }       # TeamState.status
enum MoveMode { HALTED, TACTICAL, TERRAIN_DASH, CROSS_DASH, ROAD_DASH }   # UnitInstance / TeamState.move_mode

const MOVE_NAMES := ["Halted", "Tactical", "Terrain Dash", "Cross-Country Dash", "Road Dash"]

## Stored in movement / cross_skill fields when the source says "AUTO" or "Unlimited".
const AUTO := -1
const RIDERS_ON_TOP := 3                        # infantry models that can ride on top of one ground vehicle
## Names of the data files of the C# classes NationDB and FormationDB (GDScript cannot read their constants).
const NATIONS_FILE := "nations.json"                     # NationDB.FILE_NAME
const FORMATIONS_USER_DIR := "user://formations"         # FormationDB.USER_DIR
const FORMATION_SUFFIX := "_formation_data.json"         # FormationDB.SUFFIX
