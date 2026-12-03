class_name BattleDefs
extends RefCounted
## Constants and enums of the battle classes, which are C# (csharp/battle/): GDScript cannot read C# constants or
## enums, so GDScript code uses these. Keep them the same as in BattleState.cs.

enum Phase { STARTING, MOVEMENT, SHOOTING, ARTILLERY, ASSAULT }
const PHASE_NAMES := ["Starting Step", "Movement Step", "Shooting Step", "Artillery Step", "Assault Step"]
const MAX_PLAYERS := 4
const PLAYER_COLORS := ["#1f4f9a", "#a82a1a", "#1d7a3a", "#7a3d94"]
const TEAM_NAMES := ["Team A", "Team B", "Team C", "Team D"]
## The tabs of the battle screen (BattleScreen.TAB_*; GDScript cannot read C# constants).
const TAB_ARMIES := 0
const TAB_STEP := 1
const TAB_LOG := 2
## The "Tactical over 25cm" choice of the Movement step (MovementPanel.FAST_TACTICAL).
const FAST_TACTICAL := 100
## First letter of a unit / model code (see BattleState.type_letter).
const TYPE_NAMES := {"I": "Infantry", "T": "Tanks", "A": "Artillery", "C": "Carriers / transports", "H": "Helicopters", "P": "Planes"}
