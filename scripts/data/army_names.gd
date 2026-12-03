class_name ArmyNames
extends RefCounted
## A free army name ("Red Guard (2)"). The rest of the saved-army files is C# (csharp/data/ArmyFiles.cs), but this
## takes a Callable from GDScript (the caller's check, often a lambda), and Godot's C# loses GDScript lambdas passed
## to it (only object + method callables survive), so it stays GDScript. ArmyFiles has its own C# copy for its zips.


## `army_name` itself when `check` (name -> "" or where it is used) finds it free, else "name (2)", "name (3)" ...
static func free_name(army_name: String, check: Callable) -> String:
	var base: String = army_name.strip_edges()
	if base == "":
		base = "Army"
	if str(check.call(base)) == "":
		return base
	var rx: RegEx = RegEx.create_from_string("^(.*) \\((\\d+)\\)$")       # "Red Guard (2)" counts on from 2
	var m: RegExMatch = rx.search(base)
	var n: int = 2
	if m != null:
		base = m.get_string(1)
		n = int(m.get_string(2)) + 1
	while str(check.call("%s (%d)" % [base, n])) != "":
		n += 1
	return "%s (%d)" % [base, n]
