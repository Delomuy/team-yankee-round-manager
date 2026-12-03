using System;
using System.Collections.Generic;

namespace TYHelper;

/// <summary>
/// Godot's own sort (core/templates/sort_array.h, used by Array.sort_custom): introsort, then insertion sort. It is
/// not stable, so equal items can come out in another order than .NET's sorts give; this one gives exactly the order
/// the GDScript version of the program gave. `less(a, b)` = a goes before b.
/// </summary>
internal static class GdSort
{
	private const int Threshold = 16;

	public static void SortCustom<T>(IList<T> a, Func<T, T, bool> less)
	{
		int n = a.Count;
		if (n == 0)
			return;
		Introsort(a, less, 0, n, BitLog(n) * 2);
		FinalInsertionSort(a, less, 0, n);
	}

	private static int BitLog(int n)
	{
		int k = 0;
		for (; n != 1; n >>= 1)
			k++;
		return k;
	}

	private static T MedianOf3<T>(Func<T, T, bool> less, T a, T b, T c)
	{
		if (less(a, b))
		{
			if (less(b, c))
				return b;
			return less(a, c) ? c : a;
		}
		if (less(a, c))
			return a;
		return less(b, c) ? c : b;
	}

	private static void Introsort<T>(IList<T> a, Func<T, T, bool> less, int first, int last, int maxDepth)
	{
		while (last - first > Threshold)
		{
			if (maxDepth == 0)
			{
				PartialSort(a, less, first, last, last);
				return;
			}
			maxDepth--;
			int cut = Partition(a, less, first, last, MedianOf3(less, a[first], a[first + (last - first) / 2], a[last - 1]));
			Introsort(a, less, cut, last, maxDepth);
			last = cut;
		}
	}

	private static int Partition<T>(IList<T> a, Func<T, T, bool> less, int first, int last, T pivot)
	{
		while (true)
		{
			while (less(a[first], pivot))
				first++;
			last--;
			while (less(pivot, a[last]))
				last--;
			if (!(first < last))
				return first;
			(a[first], a[last]) = (a[last], a[first]);
			first++;
		}
	}

	private static void PushHeap<T>(IList<T> a, Func<T, T, bool> less, int first, int hole, int top, T value)
	{
		int parent = (hole - 1) / 2;
		while (hole > top && less(a[first + parent], value))
		{
			a[first + hole] = a[first + parent];
			hole = parent;
			parent = (hole - 1) / 2;
		}
		a[first + hole] = value;
	}

	private static void AdjustHeap<T>(IList<T> a, Func<T, T, bool> less, int first, int hole, int len, T value)
	{
		int top = hole;
		int second = 2 * hole + 2;
		while (second < len)
		{
			if (less(a[first + second], a[first + second - 1]))
				second--;
			a[first + hole] = a[first + second];
			hole = second;
			second = 2 * (second + 1);
		}
		if (second == len)
		{
			a[first + hole] = a[first + second - 1];
			hole = second - 1;
		}
		PushHeap(a, less, first, hole, top, value);
	}

	private static void PopHeap<T>(IList<T> a, Func<T, T, bool> less, int first, int last, int result, T value)
	{
		a[result] = a[first];
		AdjustHeap(a, less, first, 0, last - first, value);
	}

	private static void MakeHeap<T>(IList<T> a, Func<T, T, bool> less, int first, int last)
	{
		if (last - first < 2)
			return;
		int len = last - first;
		int parent = (len - 2) / 2;
		while (true)
		{
			AdjustHeap(a, less, first, parent, len, a[first + parent]);
			if (parent == 0)
				return;
			parent--;
		}
	}

	private static void PartialSort<T>(IList<T> a, Func<T, T, bool> less, int first, int last, int middle)
	{
		MakeHeap(a, less, first, middle);
		for (int i = middle; i < last; i++)
			if (less(a[i], a[first]))
				PopHeap(a, less, first, middle, i, a[i]);
		while (middle - first > 1)                       // sort_heap
		{
			middle--;
			PopHeap(a, less, first, middle, middle, a[middle]);
		}
	}

	private static void UnguardedLinearInsert<T>(IList<T> a, Func<T, T, bool> less, int last, T value)
	{
		int next = last - 1;
		while (less(value, a[next]))
		{
			a[last] = a[next];
			last = next;
			next--;
		}
		a[last] = value;
	}

	private static void LinearInsert<T>(IList<T> a, Func<T, T, bool> less, int first, int last)
	{
		T value = a[last];
		if (less(value, a[first]))
		{
			for (int i = last; i > first; i--)
				a[i] = a[i - 1];
			a[first] = value;
		}
		else
			UnguardedLinearInsert(a, less, last, value);
	}

	private static void InsertionSort<T>(IList<T> a, Func<T, T, bool> less, int first, int last)
	{
		if (first == last)
			return;
		for (int i = first + 1; i != last; i++)
			LinearInsert(a, less, first, i);
	}

	private static void FinalInsertionSort<T>(IList<T> a, Func<T, T, bool> less, int first, int last)
	{
		if (last - first > Threshold)
		{
			InsertionSort(a, less, first, first + Threshold);
			for (int i = first + Threshold; i != last; i++)
				UnguardedLinearInsert(a, less, i, a[i]);
		}
		else
			InsertionSort(a, less, first, last);
	}
}
