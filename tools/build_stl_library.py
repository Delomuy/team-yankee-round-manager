"""Writes <STL folder>/stl_library.json: which STL files make each Team Yankee vehicle, for TY helper's
"Export 3D print..." (PrintExport / StlLibrary). Run again after adding or moving STL files:

    python tools/build_stl_library.py ["..\\STL for Team Yankee"]

KITS: one kit = the files of one model set, in groups the export window offers:
  Hull (pick one), Turret (one or none), Gun (one or none), Extras (any number: cupolas, machine guns ...).
  Groups are regular expressions on the file names (case-insensitive) in the kit's folder(s).
  "up": the axis that is up in the files ("y" for the 1-100 kits, "z" for the others), "scale": to 1:100 mm.
VEHICLES: Team Yankee model name (as in the cards' sizes, e.g. "T-72B") -> the kits that can make it, each with
  the parts picked by default (substrings of file names). Several entries = several model options: the export
  window lets the user choose, and remembers the choice.
"""
import json, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..", "..", "STL for Team Yankee"))
MODEL = (".stl",)
US, UK, DE, NL = r"NATO\USA", r"NATO\UK", r"NATO\GERMANY", r"NATO\NETHERLANDS"
SU, SE = r"WARSAW PACT\URSS", r"NEUTRAL NATIONS\SWEDEN"
M113 = US + r"\M113\100_m113a1_part1"
M109A, M109B = US + r"\M109\100_m109_a0_a1_a3", US + r"\M109\100_m109_a2_a5"
HMV = US + r"\HMMWV (humbee)"
GEP = DE + r"\Easy Print - Flakpanzer Gepard & Cheetah PRTL 1_100 - 5654797\files"
SE_FILES = lambda name: SE + "\\" + name + r"\files"

# kit id: (title, [(folder, group, regex)], options)
KITS = {
    # ---------------------------------------------------------------- USA
    "m1a1_aim": ("M1A1 AIM Abrams (1-100 kit)", [
        (US + r"\M1A1 AIM Abrams", "Hull", r"abrams-.*20"), (US + r"\M1A1 AIM Abrams", "Turret", r"turret"),
        (US + r"\M1A1 AIM Abrams", "Extras", r"cuppola|M240")], {}),
    "bradley": ("M2 / M3 Bradley (1-100 kit)", [
        (US + r"\bradly", "Hull", r"bradley m[23]-"), (US + r"\bradly", "Turret", r"turret")], {}),
    "m113": ("M113 family (1-100 kit)", [
        (M113, "Hull", r"."),
        (M113, "Turret", r"turret"),
        (M113, "Extras", r"cuppola|mg|mortar|hatch|trim vane|mk19"),
        (US + r"\M113\100_M113CR-Lynx", "Extras", r"50cal|cuppola")], {}),
    "lynx": ("M113 C&R Lynx (1-100 kit)", [
        (US + r"\M113\100_M113CR-Lynx", "Hull", r"lynx-|m113CR-"), (US + r"\M113\100_M113CR-Lynx", "Turret", r"turret"),
        (US + r"\M113\100_M113CR-Lynx", "Extras", r"50cal|cuppola"), (M113, "Extras", r"cuppola mg mount front open")], {}),
    "m113as4": ("M113 AS4 (1-100 kit)", [
        (US + r"\M113\100_M113_AS4", "Hull", r"AS4-20"), (US + r"\M113\100_M113_AS4", "Turret", r"turret"),
        (US + r"\M113\100_M113_AS4", "Extras", r"hatch")], {}),
    "vads_itv": ("M163 VADS / M901 ITV (one-piece prints)", [
        (US + r"\M109\M901-M163 VADS", "Hull", r"VADS_V2"), (US + r"\M109\M901-M163 VADS", "Turret", r"turret|ITV")], {}),
    "m109": ("M109 family (1-100 kits)", [
        (M109A, "Hull", r"-41"), (M109B, "Hull", r"-42"),
        (M109A, "Turret", r"turret"), (M109B, "Turret", r"turret"),
        (M109A, "Gun", r"gun"), (M109B, "Gun", r"gun"),
        (M109B, "Extras", r"cuppola|50cal|rear spade")], {}),
    "m109a3g_chassis": ("M109A3G firing chassis (one-piece print)", [(US + r"\M109", "Hull", r"M109A3G_Firing")], {}),
    "m60": ("M60 Patton (hull + turret prints)", [
        (US + r"\M60 1_100 - 7334179\files", "Hull", r"Hull"), (US + r"\M60 1_100 - 7334179\files", "Turret", r"Turret"),
        (US + r"\Gun-M60", "Extras", r".")], {}),
    "m551": ("M551 Sheridan (hull + turret prints)", [
        (US + r"\M551 Sheridan tank - 3712667\files", "Hull", r"Hull"), (US + r"\M551 Sheridan tank - 3712667\files", "Turret", r"Turret")], {}),
    "lav": ("LAV family (1-100 kit)", [
        (US + r"\LAV", "Hull", r"LAV-\w+ \d+\.STL$"), (US + r"\LAV", "Turret", r"turret"),
        (US + r"\LAV", "Extras", r"wheel|crane")], {}),
    "hmmwv": ("HMMWV (all the Humvee prints)", [
        (HMV, "Hull", r"^(HWWMV correct sca|hamvee|Humvee|hammve)"),
        (HMV + r"\15mm HMMWV Red-T Bushmaster 25mm cannon - 5427459\files", "Hull", r"hummer"),
        (HMV, "Turret", r"^torreta"),
        (HMV + r"\15MM HMMWV HUMMER GUNNERS - 5415656\files", "Turret", r"."),
        (HMV + r"\1-100 Humvee Mk.19 & .50cal - 2862584\files", "Turret", r"."),
        (HMV + r"\15mm HMMWV Red-T Bushmaster 25mm cannon - 5427459\files", "Turret", r"bush")], {}),
    "stryker": ("Stryker family (1-100 kits)", [
        (US + r"\Stryker\100_stryker_pack1", "Hull", r"stryker (icv|rv|mev|atgm)-"),
        (US + r"\Stryker\100_m1128_stryker_mgs", "Hull", r"mgs-21"),
        (US + r"\Stryker\100_m1296_dragoon_and_m1126_CROWS-J", "Hull", r"dragoon-"),
        (US + r"\Stryker\100_stryker_pack1", "Turret", r"weapon station|turret"),
        (US + r"\Stryker\100_m1128_stryker_mgs", "Turret", r"turret"),
        (US + r"\Stryker\100_m1296_dragoon_and_m1126_CROWS-J", "Turret", r"turret|CROWS"),
        (US + r"\Stryker\100_stryker_pack1", "Extras", r"M240|aerial|wire"),
        (US + r"\Stryker\100_m1128_stryker_mgs", "Extras", r"50cal")], {}),
    # ---------------------------------------------------------------- UK
    "challenger1": ("Challenger 1 (hull + turret prints)", [
        (UK + r"\Challenger 1", "Hull", r"Hull"), (UK + r"\Challenger 1", "Turret", r"Turret")], {}),
    "centurion": ("Centurion Mk 3 / Mk 5 (1-100 kit)", [
        (UK + r"\100_centurion_35", "Hull", r"."), (UK + r"\100_centurion_35", "Turret", r"turret"),
        (UK + r"\100_centurion_35", "Extras", r"fascine")], {}),
    # ---------------------------------------------------------------- West Germany / Netherlands
    "leopard2": ("Leopard 2 / 2A5 / 2A6 (1-100 kit)", [
        (DE + r"\100_leopard_2-2a5-2a6", "Hull", r"leopard 2(A6)?-2"), (DE + r"\100_leopard_2-2a5-2a6", "Turret", r"turret")], {}),
    "gepard_parts": ("Gepard / Cheetah PRTL in parts (Easy Print)", [
        (GEP, "Hull", r"Hull_Middle"), (GEP, "Turret", r"_Turret\.stl$"), (GEP, "Gun", r"Gun_Left"),
        (GEP, "Extras", r"Gun_Right|Tracks|Radar|Turret_Pin")], {}),
    "gepard_one": ("Gepard / Cheetah PRTL one piece (Easy Print)", [(GEP, "Hull", r"^(Cheetah_PRTL|Flakpanzer_Gepard)\.stl$")], {}),
    "ypr765": ("YPR-765 / AIFV-B family (1-100 kit)", [
        (NL + r"\100_YPR-765_family", "Hull", r"ypr765(-23| PRI)"), (NL + r"\100_YPR-765_family", "Turret", r"turret"),
        (M113, "Turret", r"m901a1 ITV turret(-3| retracted-2)"),
        (NL + r"\100_YPR-765_family", "Extras", r"cuppola|50cal|FN MAG")], {}),
    # ---------------------------------------------------------------- Sweden
    "bkan": ("Bandkanon 1 (hull + gun prints)", [
        (SE_FILES("1_100 Bandkanon 1 - 3387889"), "Hull", r"Hull"), (SE_FILES("1_100 Bandkanon 1 - 3387889"), "Gun", r"Gun")], {}),
    "ikv91": ("Ikv 91 (prints)", [
        (SE_FILES("1_285 Infanterikanonvagn 91 (IKV91) - 4884431"), "Hull", r"repaired(\.stl|_PosableBody|_withoutTurret)"),
        (SE_FILES("1_285 Infanterikanonvagn 91 (IKV91) - 4884431"), "Turret", r"Turret")], {}),
    "pbv302": ("Pbv 302 (1:285 prints, scaled x2.85)", [
        (SE_FILES("1_285 Pansarbandvagn 302 - 4868493"), "Hull", r"repaired|finer")], {"scale": 2.85}),
    "pvrbv551": ("Pvrbv 551 (prints)", [
        (SE_FILES("PVRB 551 Swedish TOW_AA Carrier (Tow, Bill and all in one included) - 4507737"), "Hull", r"PVRBV|New_551"),
        (SE_FILES("PVRB 551 Swedish TOW_AA Carrier (Tow, Bill and all in one included) - 4507737"), "Turret", r"Bill|TOW_launcher")], {}),
    "strv104": ("Strv 104 (hull + turret prints)", [
        (SE_FILES("Strv 104 - 6115170"), "Hull", r"hull"), (SE_FILES("Strv 104 - 6115170"), "Turret", r"turret")], {}),
    "epbv3022": ("Epbv 3022 (one-piece print)", [(SE_FILES("Swedish AOP Track EPBV-3022 - 4439560"), "Hull", r".")], {}),
    "strv103": ("Strv 103 S-tank (prints)", [
        (SE_FILES("Swedish S-tank Stridsvagn 103 (1-100) - 1340223"), "Hull", r"simple|fixednetfab|jerry_cans"),
        (SE_FILES("Swedish S-tank Stridsvagn 103 (1-100) - 1340223"), "Extras", r"dozer_blade")],
        {"scales": {"100_STRV_103_with_jerry_cans__rear_panniers.stl": 10.0,
                    "100_STRV_103_with_jerry_cans_rear_panniers__blade.stl": 10.0}}),
    # ---------------------------------------------------------------- USSR
    "t72": ("T-72 family (1-100 kit)", [
        (SU + r"\T72", "Hull", r"T72(A|B|BM|BV|M1)-"), (SU + r"\T72", "Turret", r"T72\w* turret-4|T72B-late turret"),
        (SU + r"\T72", "Extras", r"turret mg")], {}),
    "t80": ("T-80 / T-80B / T-80BV (1-100 kit)", [
        (SU + r"\T80", "Hull", r"T80(B|BV)?(-| early-)\d"), (SU + r"\T80", "Turret", r"turret-\d"),
        (SU + r"\T80", "Extras", r"turret mg")], {}),
    "t80u": ("T-80U / T-80UK (1-100 kit)", [
        (SU + r"\T80\100_t-80u_t-80uk", "Hull", r"T80U-13"), (SU + r"\T80\100_t-80u_t-80uk", "Turret", r"turret"),
        (SU + r"\T80\100_t-80u_t-80uk", "Extras", r"cuppola|pintle")], {}),
    "t64": ("T-64 family (1-100 kit)", [
        (SU + r"\t64\100_T64_family", "Hull", r"T64(A|B|BV|R)?[- ](early-|late-)?\d|T64(A|B|R|BV)?-(?!.*turret)"),
        (SU + r"\t64\100_T64_family", "Turret", r"turret(?! mg)"),
        (SU + r"\t64\100_T64_family", "Extras", r"cuppola|gill panels|turret mg")], {}),
    "t64b_print": ("T-64B (hull + turret prints)", [
        (SU + r"\t64", "Hull", r"Hull"), (SU + r"\t64", "Turret", r"Turret"), (SU + r"\t64", "Extras", r"cupola")], {}),
    "t55": ("T-54 / T-55 / T-62 / ZSU-57-2 (1-100 kit)", [
        (SU + r"\100_T54-T55-T62-ZSU572", "Hull", r"(T54[\w-]*|T55A?|T62|ZSU-57-2 hull)-(?!.*turret)"),
        (SU + r"\100_T54-T55-T62-ZSU572", "Turret", r"turret")], {}),
    "t55am2": ("T-55AM2 (1-100 kit)", [
        (SU + r"\100_T55-am2", "Hull", r"am2-7"), (SU + r"\100_T55-am2", "Turret", r"turret-5"),
        (SU + r"\100_T55-am2", "Extras", r"turret mg")], {}),
    "bmp": ("BMP-1 / BMP-2 (1-100 kit)", [
        (SU + r"\BMP\100_bmp1_bmp2", "Hull", r"bmp[12]-"), (SU + r"\BMP\100_bmp1_bmp2", "Turret", r"turret")], {}),
    "btr60": ("BTR-60 (1-100 kit)", [
        (SU + r"\BTR\100_btr60", "Hull", r"btr60p"), (SU + r"\BTR\100_btr60", "Turret", r"turret")], {}),
    "brdm2": ("BRDM-2 family (1-100 kit)", [
        (SU + r"\BRDM\100_brdm-2", "Hull", r"^1-100 brdm-2"),
        (SU + r"\BRDM\100_brdm-2", "Turret", r"turret"),
        (SU + r"\BRDM\100_brdm-2", "Extras", r"gaskin missiles")], {}),
    "2s1": ("2S1 Carnation (prints in parts)", [
        (SU + r"\2s1 artilleria", "Hull", r"Hull"), (SU + r"\2s1 artilleria", "Turret", r"Turret"),
        (SU + r"\2s1 artilleria", "Gun", r"Cannon"), (SU + r"\2s1 artilleria", "Extras", r"Tread")], {}),
    "2s3m": ("2S3M Acacia (hull + turret + gun prints)", [
        (SU + r"\2S3M - 5437936\files", "Hull", r"Hull"), (SU + r"\2S3M - 5437936\files", "Turret", r"Turret"),
        (SU + r"\2S3M - 5437936\files", "Gun", r"Gun")], {}),
    "2s3_one": ("2S3 Acacia (one-piece print)", [(SU + r"\acacia (rusian artillery)", "Hull", r".")], {}),
    "bm21": ("BM-21 Hail (truck + launcher prints)", [
        (SU + r"\BM-21 camion lanza misiles ruso", "Hull", r"body\.stl"), (SU + r"\BM-21 camion lanza misiles ruso", "Turret", r"MRL")], {}),
    "tos1": ("TOS-1 (hull + launcher prints)", [
        (SU + r"\TOS-1 termobarik", "Hull", r"Hull"), (SU + r"\TOS-1 termobarik", "Turret", r"Turret")], {}),
    "su25": ("Su-25 (one-piece print)", [(SU + r"\SU-25", "Hull", r".")], {}),
}

# Team Yankee model name -> [(kit, {group: file name part or [parts]}, label)]
def v(kit, label="", **pick):
    return (kit, pick, label)


VEHICLES = {
    "M1 Abrams": [v("m1a1_aim", "nearest: M1A1 AIM kit (120mm gun)", Hull="abrams-20.STL", Turret="turret-early-12", Extras=["cuppola-4.STL"])],
    "IPM1 Abrams": [v("m1a1_aim", "nearest: M1A1 AIM kit (120mm gun)", Hull="abrams-20.STL", Turret="turret-early-12", Extras=["cuppola-4.STL"])],
    "M1A1 Abrams": [v("m1a1_aim", Hull="abrams-20.STL", Turret="turret-mid-12", Extras=["cuppola-4.STL"])],
    "M1A1HC Abrams": [v("m1a1_aim", Hull="abrams-20.STL", Turret="turret-late-12", Extras=["cuppola-4.STL"])],
    "M2 Bradley": [v("bradley", Hull="bradley m2-27", Turret="raised-11")],
    "M3 Bradley": [v("bradley", Hull="bradley m3-27", Turret="raised-11")],
    "M3A2 Bradley": [v("bradley", Hull="bradley m3-27", Turret="raised-11")],
    "M113": [v("m113", Hull="m113a1-9", Extras=["m113a1 cuppola-3"])],
    "M113 OP": [v("m113", Hull="m113a1-9", Extras=["m113a1 cuppola-3"])],
    "M113 Scout": [v("m113", Hull="m113a1 acav-9", Extras=["ACAV cuppola-1", "50cal mg-ACAV-1"])],
    "Recce M113": [v("m113", Hull="m113a1 acav-9", Extras=["ACAV cuppola-1", "50cal mg-ACAV-1"])],
    "M113 FIST": [v("m113", Hull="FIST-V late-8", Turret="FIST-V turret-2")],
    "M106": [v("m113", Hull="m106a1-6", Extras=["m106 mortar -4"])],
    "M106 (107mm mortar)": [v("m113", Hull="m106a1-6", Extras=["m106 mortar -4"])],
    "M106 107mm": [v("m113", Hull="m106a1-6", Extras=["m106 mortar -4"])],
    "M125": [v("m113", Hull="m125a1-8", Extras=["m125 mortar -4"])],
    "M125 (81mm)": [v("m113", Hull="m125a1-8", Extras=["m125 mortar -4"])],
    "M125 81mm": [v("m113", Hull="m125a1-8", Extras=["m125 mortar -4"])],
    "M163 VADS": [v("m113", Hull="vulcan late-5", Turret="vulcan turret late-8"),
                  v("vads_itv", Hull="VADS_V2", Turret="VADS_turret_V2")],
    "M901 ITV (TOW)": [v("m113", Hull="m901a1 ITV-8", Turret="m901a1 ITV turret-3"), v("vads_itv", "M113 hull from the VADS print", Hull="VADS_V2", Turret="ITV")],
    "M901 ITV (TOW-2)": [v("m113", Hull="m901a1 ITV-8", Turret="m901a1 ITV turret-3"), v("vads_itv", "M113 hull from the VADS print", Hull="VADS_V2", Turret="ITV")],
    "NM135": [v("m113", Hull="nm135-2", Turret="nm135 turret-4", Extras=["nm135 mg3"])],
    "NM135 Scout": [v("m113", Hull="nm135-2", Turret="nm135 turret-4", Extras=["nm135 mg3"])],
    "NM142 (TOW-2)": [v("m113", Hull="nm142-5", Turret="nm142 turret-3", Extras=["nm142 cuppola with mg3-3"])],
    "NM142 (iTOW)": [v("m113", Hull="nm142-5", Turret="nm142 turret-3", Extras=["nm142 cuppola with mg3-3"])],
    "Lynx": [v("lynx", Hull="lynx-4", Turret="lynx turret 3.STL", Extras=["50cal mg-1"])],
    "M109": [v("m109", Hull="m109a1-a3 -41.STL", Turret="m109a3 turret", Gun="m109a2 gun", Extras=["cuppola-4 closed.STL", "50cal mg-2.STL"])],
    "M109 (155mm)": [v("m109", Hull="m109a1-a3 -41.STL", Turret="m109a3 turret", Gun="m109a2 gun", Extras=["cuppola-4 closed.STL", "50cal mg-2.STL"])],
    "M109A3": [v("m109", Hull="m109a1-a3 -41.STL", Turret="m109a3 turret", Gun="m109a2 gun", Extras=["cuppola-4 closed.STL", "50cal mg-2.STL"])],
    "M09A2": [v("m109", Hull="m109a2-42.STL", Turret="m109a2 turret", Gun="m109a2 gun", Extras=["cuppola-4 closed.STL", "50cal mg-2.STL"])],
    "M109G": [v("m109", Hull="m109a0-41.STL", Turret="m109a0-a1 turret", Gun="m109a0 gun", Extras=["cuppola-4 closed.STL"])],
    "M109A3G": [v("m109", Hull="m109a1-a3 -41.STL", Turret="m109a3 turret", Gun="m109a2 gun", Extras=["cuppola-4 closed.STL"]),
                v("m109a3g_chassis", Hull="M109A3G")],
    "M109A3GN": [v("m109", Hull="m109a1-a3 -41.STL", Turret="m109a3 turret", Gun="m109a2 gun", Extras=["cuppola-4 closed.STL"]),
                 v("m109a3g_chassis", Hull="M109A3G")],
    "M60 Patton": [v("m60", Hull="M60Hull", Turret="M60Turret")],
    "M60 Patton (ERA)": [v("m60", "no ERA blocks in this print", Hull="M60Hull", Turret="M60Turret")],
    "M551 Sheridan": [v("m551", Hull="Hull_1", Turret="Turret")],
    "LAV-25": [v("lav", Hull="LAV-25 14", Turret="LAV-25 turret 3.STL")],
    "Coyote": [v("lav", "nearest: LAV-25", Hull="LAV-25 14", Turret="LAV-25 turret 3.STL")],
    "LAV-AT (TOW)": [v("lav", Hull="LAV-AT 5", Turret="LAV-AT turret 2")],
    "LAV-AT (TOW-2)": [v("lav", Hull="LAV-AT 5", Turret="LAV-AT turret 2")],
    "LAV-M": [v("lav", Hull="LAV-M 2")],
    "HMMWV": [v("hmmwv", Hull="HWWMV correct scale.stl")],
    "HMMWV OP": [v("hmmwv", Hull="HWWMV correct scale.stl")],
    "HMMWV-M2": [v("hmmwv", Hull="HWWMV correct scale.stl", Turret="torreta .50 con escudo"), v("hmmwv", "Mk.19 & .50cal set", Hull="Humvee (1)", Turret="50_Cal")],
    "HMMWV-MK19": [v("hmmwv", Hull="HWWMV correct scale.stl", Turret="torreta lanza granadas"), v("hmmwv", "Mk.19 & .50cal set", Hull="Humvee (1)", Turret="Mk19")],
    "HMMWV-TOW": [v("hmmwv", Hull="hammve con tow 1"), v("hmmwv", Hull="HWWMV correct scale.stl", Turret="torreta tow 1")],
    "HMMWV-TOW-2": [v("hmmwv", Hull="hammve con tow 1"), v("hmmwv", Hull="HWWMV correct scale.stl", Turret="torreta tow 1")],
    "HMMWV (Minigun)": [v("hmmwv", Hull="HWWMV correct scale.stl", Turret="MINIGUN_CMDR")],
    "HMMWV Stinger": [v("hmmwv", Hull="HWWMV correct scale.stl", Turret="HWWMV_stingerM")],
    # UK
    "Challenger": [v("challenger1", Hull="Hull", Turret="Turret")],
    "Challenger (ROMOR)": [v("challenger1", "no ROMOR armour in this print", Hull="Hull", Turret="Turret")],
    "Centurion": [v("centurion", Hull="centurion 5-3", Turret="turret 105-4")],
    "Centurion DK": [v("centurion", Hull="centurion 5-3", Turret="turret 105-4")],
    "Strv 104 Centurion": [v("strv104", Hull="hull", Turret="turret"), v("centurion", "Centurion kit", Hull="centurion 5-3", Turret="turret 105-4")],
    # West Germany / Netherlands / Belgium
    "Leopard 2": [v("leopard2", Hull="leopard 2-2", Turret="leopard 2 turret-2.STL")],
    "Leopard 2A5": [v("leopard2", Hull="leopard 2-2", Turret="leopard 2A5 turret-2.STL")],
    "Gepard": [v("gepard_parts", Hull="Gep_Hull", Turret="Gep_Turret.stl", Gun="Gep_Gun_Left",
                 Extras=["Gep_Gun_Right", "Gep_Tracks_Left", "Gep_Tracks_Right", "Gep_Radar_Base", "Gep_Radar_Dish",
                         "Gep_Radar_Reciever", "Gep_Front_Radar", "Gep_Turret_Pin"]),
               v("gepard_one", Hull="Flakpanzer_Gepard")],
    "PRTL": [v("gepard_parts", Hull="Cheetah_PRTL_Hull", Turret="Cheetah_PRTL_Turret.stl", Gun="Cheetah_PRTL_Gun_Left",
               Extras=["Cheetah_PRTL_Gun_Right", "Cheetah_PRTL_Tracks_Left", "Cheetah_PRTL_Tracks_Right", "Cheetah_PRTL_Radar_Base",
                       "Cheetah_PRTL_Radar_Dish", "Cheetah_PRTL_Radar_Mast", "Gep_Front_Radar", "Gep_Turret_Pin"]),
             v("gepard_one", Hull="Cheetah_PRTL.stl")],
    "YPR-765": [v("ypr765", Hull="PRI 25mm late", Turret="ypr765 turret-11.STL")],
    "YPR-765 OP": [v("ypr765", Hull="PRI command-23 late", Extras=["plain cuppola-1 closed", "50cal mg-2.STL"])],
    "YPR-765 PRAT (TOW-2)": [v("ypr765", Hull="PRAT late", Turret="ITV turret-3")],
    "YPR-765 PRAT (iTOW)": [v("ypr765", Hull="PRAT late", Turret="ITV turret-3")],
    "AIFV-B-C25": [v("ypr765", Hull="PRI 25mm late", Turret="ypr765 turret-11.STL")],
    "AIFV-B-.50": [v("ypr765", Hull="PRI-50 late", Extras=["ACAV cuppola-1 closed", "50cal mg-ACAV-2.STL"])],
    "AIFV-B OP": [v("ypr765", Hull="PRI command-23 late", Extras=["plain cuppola-1 closed", "50cal mg-2.STL"])],
    # Sweden
    "Bandkanon 1": [v("bkan", Hull="Hull", Gun="Gun")],
    "Ikv 91": [v("ikv91", Hull="PosableBody", Turret="PosableTurret"), v("ikv91", "one piece", Hull="repaired.stl")],
    "Pbv 302": [v("pbv302", Hull="repaired")],
    "Pbv 302 Scout": [v("pbv302", Hull="repaired")],
    "Pvrbv 551": [v("pvrbv551", Hull="PVRBV_551_round", Turret="TOW_launcher"), v("pvrbv551", "TOW-2 version (one piece)", Hull="PVRBV_511-TOW-2")],
    "Strv 103 S-Tank": [v("strv103", Hull="fixednetfab"), v("strv103", "simple", Hull="STRV_103_simple")],
    "Epbv 3022 OP": [v("epbv3022", Hull="Epbv")],
    # USSR and Warsaw Pact
    "T-72": [v("t72", Hull="T72A-4.STL", Turret="T72A turret", Extras=["T72 turret mg-4"])],
    "T-72M": [v("t72", Hull="T72M1-4.STL", Turret="T72A turret", Extras=["T72 turret mg-4"])],
    "T-72FM1": [v("t72", Hull="T72M1-4.STL", Turret="T72A turret", Extras=["T72 turret mg-4"])],
    "T-72FM2": [v("t72", Hull="T72M1-4.STL", Turret="T72A turret", Extras=["T72 turret mg-4"])],
    "T-72B": [v("t72", Hull="T72B-4.STL", Turret="T72B turret", Extras=["T72 turret mg-4"])],
    "T-80": [v("t80", Hull="T80BV-12.STL", Turret="T80BV turret-12", Extras=["T80BV turret mg-closed"]),
             v("t80", "T-80B", Hull="T80B-32 early.STL", Turret="T80B turret-11.STL", Extras=["T80B turret mg-closed"]),
             v("t80u", "T-80U", Hull="T80U-13 fuel.STL", Turret="T80U turret", Extras=["cuppola-closed", "pintle"])],
    "T-64": [v("t64", Hull="T64B-27.STL", Turret="T64B turret-14.STL", Extras=["T64 turret mg-closed"]),
             v("t64b_print", "T-64B prints (hollowed hull)", Hull="Hull", Turret="Turret", Extras=["cupola"])],
    "T-64BV": [v("t64", Hull="T64BV-27.STL", Turret="T64BV turret", Extras=["T64 turret mg-closed"]),
               v("t64b_print", "T-64B prints (hollowed hull)", Hull="Hull", Turret="Turret", Extras=["cupola"])],
    "T-55": [v("t55", Hull="T55A-3", Turret="T55A turret")],
    "T-55M": [v("t55", "nearest: T-55A", Hull="T55A-3", Turret="T55A turret")],
    "T-55AM": [v("t55am2", "nearest: T-55AM2", Hull="am2-7.STL", Turret="turret-5.STL", Extras=["turret mg"])],
    "T-55AM2": [v("t55am2", Hull="am2-7.STL", Turret="turret-5.STL", Extras=["turret mg"])],
    "T-55AM2 (AT-10)": [v("t55am2", Hull="am2-7.STL", Turret="turret-5.STL", Extras=["turret mg"])],
    "T-62": [v("t55", Hull="T62-2", Turret="T62 turret")],
    "T-62M": [v("t55", "nearest: T-62", Hull="T62-2", Turret="T62 turret")],
    "ZSU-57-2": [v("t55", Hull="ZSU-57-2 hull-1", Turret="ZSU-57-2 turret")],
    "BMP-1": [v("bmp", Hull="bmp1-4", Turret="bmp1 turret-missile")],
    "BMP-1 OP": [v("bmp", Hull="bmp1-4", Turret="bmp1 turret-1")],
    "BMP-1 Scout": [v("bmp", Hull="bmp1-4", Turret="bmp1 turret-missile")],
    "BMP-2": [v("bmp", Hull="bmp2-1", Turret="bmp2 turret-missile")],
    "BMP-2 Scout": [v("bmp", Hull="bmp2-1", Turret="bmp2 turret-missile")],
    "BTR-60": [v("btr60", Hull="btr60pb-3", Turret="btr-60 turret")],
    "BTR-60 OP": [v("btr60", Hull="btr60pb-3", Turret="btr-60 turret")],
    "BRDM-2": [v("brdm2", Hull="brdm-2 late 18", Turret="brdm2 turret-3")],
    "Spandrel": [v("brdm2", Hull="AT-5 spandrel late", Turret="AT-5 spandrel turret 3")],
    "SA-9 Gaskin": [v("brdm2", Hull="AT-9 gaskin late 6", Turret="AT-9 gaskin turret", Extras=["gaskin missiles"])],
    "2S1 Carnation": [v("2s1", Hull="Hull", Turret="Turret", Gun="Cannon", Extras=["Left_Tread", "Right_Tread"])],
    "2S3 Acacia": [v("2s3m", Hull="Hull", Turret="Turret", Gun="Gun"), v("2s3_one", Hull="Acacia")],
    "2S3 Acacia with Krasnopol Projectiles": [v("2s3m", Hull="Hull", Turret="Turret", Gun="Gun"), v("2s3_one", Hull="Acacia")],
    "BM-21 Hail": [v("bm21", Hull="body", Turret="MRL")],
    "TOS-1": [v("tos1", Hull="Hull", Turret="Turret")],
    "SU-25 Frogfoot": [v("su25", Hull="su25")],
}


def up_of(name):
    return "y" if name.lower().startswith("1-100 ") else "z"


def main():
    kits_out = {}
    problems = []
    for kid, (title, specs, opts) in KITS.items():
        groups = {}
        # other groups first: the hull is what is left (a hull pattern may also match turrets)
        for folder, group, rx in sorted(specs, key=lambda s: s[1] == "Hull"):
            d = os.path.join(ROOT, folder)
            if not os.path.isdir(d):
                problems.append(f"{kid}: no folder {folder}")
                continue
            for f in sorted(os.listdir(d)):
                if f.lower().endswith(MODEL) and re.search(rx, f, re.I):
                    rel = os.path.join(folder, f).replace("\\", "/")
                    lst = groups.setdefault(group, [])
                    if rel not in lst and not any(rel in g for g in groups.values() if g is not lst):
                        lst.append(rel)
        order = ["Hull", "Turret", "Gun", "Extras"]
        files = {}
        for g in groups.values():
            for rel in g:
                files[rel] = {"up": up_of(os.path.basename(rel)),
                              "scale": float(opts.get("scales", {}).get(os.path.basename(rel), opts.get("scale", 1.0)))}
        kits_out[kid] = {"title": title,
                         "groups": [{"name": g, "pick": "any" if g == "Extras" else "one",
                                     "optional": g != "Hull", "files": groups[g]} for g in order if g in groups],
                         "files": files}
    veh_out = {}
    for name, entries in VEHICLES.items():
        out = []
        for kid, pick, label in entries:
            kit = kits_out[kid]
            chosen = {}
            for g in kit["groups"]:
                want = pick.get(g["name"])
                if want is None:
                    continue
                parts = want if isinstance(want, list) else [want]
                got = []
                for part in parts:
                    m = [f for f in g["files"] if part.lower() in os.path.basename(f).lower()]
                    if not m:
                        problems.append(f"{name} / {kid}: no {g['name']} file with '{part}'")
                    else:
                        got.append(sorted(m, key=len)[0])
                chosen[g["name"]] = got
            for g in pick:
                if g not in [x["name"] for x in kit["groups"]]:
                    problems.append(f"{name} / {kid}: kit has no group {g}")
            out.append({"kit": kid, "label": label, "pick": chosen})
        veh_out[name] = out
    lib = {"format": "TY helper STL library", "version": 1,
           "note": "Made by team-yankee-round-manager/tools/build_stl_library.py - edit that script, not this file. "
                   "Paths are relative to this folder; sizes in mm at 1:100 after 'scale'; 'up' = the files' up axis.",
           "kits": kits_out, "vehicles": veh_out}
    path = os.path.join(ROOT, "stl_library.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(lib, f, indent=1, ensure_ascii=False)
    n_files = sum(len(k["files"]) for k in kits_out.values())
    print(f"{path}: {len(kits_out)} kits, {n_files} files, {len(veh_out)} vehicles")
    write_missing(veh_out)
    for p in problems:
        print("  !", p)
    return 1 if problems else 0


# infantry / gun teams in a card's sizes (not vehicles): anything with these words
TEAM_RX = re.compile(r"team|mortar|rifle|HMG|light gun|howitzer|recoilless|Rapier|missile|\bMG\b|, and$", re.I)
MISSING_FILE = "UNITS WITHOUT STL.txt"


def write_missing(vehicles):
    """<STL folder>/UNITS WITHOUT STL.txt: the cards' models that have no STL files, by nation - vehicles and
    aircraft first, then the infantry and gun teams (no infantry STL is linked to the cards)."""
    data = os.path.join(HERE, "..", "data")
    cards = {}                               # (nation, kind, model) -> [card names]
    for dp, dn, fn in os.walk(data):
        for f in fn:
            if not f.endswith("_units.json"):
                continue
            try:
                units = json.load(open(os.path.join(dp, f), encoding="utf-8")).get("units", [])
            except (OSError, ValueError):
                continue
            for u in units:
                for o in u.get("options", []):
                    for c in o.get("composition", []):
                        name = c.get("name", "").strip()
                        if not name or name in vehicles:
                            continue
                        cat = u.get("category", "")
                        kind = "air" if cat == "air" else ("team" if cat == "ground" and TEAM_RX.search(name) else "vehicle")
                        lst = cards.setdefault((u.get("nation", "?"), kind, name), [])
                        label = f"{u.get('id', '')} {u.get('name', '')}"
                        if label not in lst:
                            lst.append(label)
    titles = {"vehicle": "VEHICLES", "air": "AIRCRAFT", "team": "INFANTRY AND GUN TEAMS"}
    lines = ["Models on the Team Yankee cards that have no STL files in this folder's stl_library.json.",
             "Made by team-yankee-round-manager/tools/build_stl_library.py (run it again after adding STL files).",
             "Without STL files, Export 3D print uses the card's WARNO model (vehicles: hull + turret with gun;",
             "infantry: the card's own figures as .obj) and never a War Thunder model.", ""]
    for kind in ("vehicle", "air", "team"):
        keys = sorted(k for k in cards if k[1] == kind)
        lines.append("=" * 100)
        lines.append(f"{titles[kind]} WITHOUT STL ({len({k[2] for k in keys})} models)")
        lines.append("=" * 100)
        nation = None
        for k in keys:
            if k[0] != nation:
                nation = k[0]
                lines.append("")
                lines.append(f"--- {nation}")
            lines.append(f"  {k[2]}")
            lines.append("      cards: " + "; ".join(sorted(cards[k])))
        lines.append("")
    path = os.path.join(ROOT, MISSING_FILE)
    with open(path, "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")
    print(f"{path}: " + ", ".join(f"{len({k[2] for k in cards if k[1] == kind})} {kind}" for kind in titles))


if __name__ == "__main__":
    sys.exit(main())
