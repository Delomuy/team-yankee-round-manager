using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;

namespace TYHelper;

/// <summary>
/// Autoload DiceInput (scenes/dice_input.tscn): asks the user for the results of real dice when Settings > "Type in
/// every dice result myself" is on. TYRules.d6() / dice() call Ask() and await Answered:
///     DiceInput.Ask(5, "To hit: 2 x M1A1 at T-72", 4)
///     var values: Array = await DiceInput.Answered
/// Only one question at a time: wait while IsBusy(). The window shows what the dice are for and what they need;
/// buttons 1-6 or typed digits enter the results. A single die is taken as soon as its button is pressed. "Roll for
/// me" (or closing the window) rolls the dice still missing.
/// </summary>
public partial class DiceInput : Node
{
	[Signal]
	public delegate void AnsweredEventHandler(GArray values);

	private AcceptDialog _dialog;
	private Label _what, _status;
	private LineEdit _field;
	private int _count;
	private bool _open;

	public override void _Ready()
	{
		_dialog = GetNode<AcceptDialog>("%Dialog");
		_what = GetNode<Label>("%What");
		_status = GetNode<Label>("%Status");
		_field = GetNode<LineEdit>("%Field");
		_dialog.Confirmed += () => Finish(Values());
		// closing the window (or Escape) rolls the missing dice instead, so a battle step never stays half done
		_dialog.Canceled += () => Finish(Values());
		_field.TextChanged += _ => Update();
		_field.TextSubmitted += _ =>
		{
			if (Values().Count == _count)
				CloseWith(Values());
		};
		foreach (Button key in GetNode("%Keys").GetChildren().OfType<Button>())
		{
			int die = int.Parse(key.Name);
			key.Pressed += () => Press(die);
		}
		GetNode<Button>("%Undo").Pressed += Undo;
		GetNode<Button>("%Clear").Pressed += () => SetValues(new List<int>());
		GetNode<Button>("%Roll").Pressed += () => CloseWith(Values());
	}

	public bool IsBusy() => _open;

	/// <summary>Opens the window for `count` (1 or more) dice; `needed` (&gt; 0) is shown as "needs N+".</summary>
	public void Ask(int count, string what, int needed)
	{
		if (count <= 0 || _open)
			throw new InvalidOperationException("DiceInput.Ask: one question at a time, for at least one die");
		_dialog.Theme ??= AppTheme.build();
		_count = count;
		string need = "";
		if (needed > 6)
			need = Fill(Lang.T("\nNeeds a 6, then %d+ on a second roll."), needed - 2);
		else if (needed > 0)
			need = Fill(Lang.T("\nEach die needs %d+ (a %d or more passes)."), needed, needed);
		_what.Text = Fill(Lang.T("%s%s\nEnter %d result%s."), what != "" ? what : "Dice roll", need, count, count == 1 ? "" : "s");
		SetValues(new List<int>());
		_open = true;
		_dialog.ResetSize();                       // shrink to the text of this question
		_dialog.PopupCentered();
		_field.GrabFocus();
	}

	private static string Fill(string format, params object[] values)
	{
		int next = 0;
		return System.Text.RegularExpressions.Regex.Replace(format, "%[sd]", _ => values[next++].ToString());
	}

	/// <summary>The results typed so far: every digit 1-6 in the field, anything else is ignored.</summary>
	private List<int> Values() => _field.Text.Where(c => c is >= '1' and <= '6').Select(c => c - '0').ToList();

	private void SetValues(List<int> values)
	{
		_field.Text = string.Join(" ", values);
		Update();
	}

	private void Update()
	{
		int n = Values().Count;
		_status.Text = n > _count
				? Fill(Lang.T("%d results entered but only %d dice were rolled: remove %d."), n, _count, n - _count)
				: Fill(Lang.T("%d of %d entered."), n, _count);
		_dialog.GetOkButton().Disabled = n != _count;
	}

	private void Press(int die)
	{
		_field.Text = (_field.Text.Trim() + " " + die).Trim();
		_field.CaretColumn = _field.Text.Length;
		Update();
		if (_count == 1 && Values().Count == 1)    // one die: take it at once
			CloseWith(Values());
	}

	private void Undo()
	{
		List<int> values = Values();
		if (values.Count > 0)
			values.RemoveAt(values.Count - 1);
		SetValues(values);
	}

	private void CloseWith(List<int> values)
	{
		_dialog.Hide();
		Finish(values);
	}

	/// <summary>Answers with `values` cut to the dice asked for and topped up with random dice.</summary>
	private void Finish(List<int> values)
	{
		if (!_open)
			return;
		_open = false;
		var result = new GArray();
		foreach (int v in values.Take(_count))
			result.Add(v);
		while (result.Count < _count)
			result.Add(GD.RandRange(1, 6));
		EmitSignal(SignalName.Answered, result);
	}
}
