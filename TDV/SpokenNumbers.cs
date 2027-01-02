/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Text;
using System.Text.RegularExpressions;

namespace TDV
{
	/// <summary>
	/// Writes the numbers in a sentence out as words before it goes to the speech engine, so the game can tell
	/// how long the speech will take ("there are 55 lines" becomes "there are fifty five lines").
	/// Kept apart from the game state so the tests can check it.
	/// </summary>
	public static class SpokenNumbers
	{
		private static readonly String[] digits = { "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen" };
		private static readonly String[] tens = { "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };
		private static readonly String[] thousands = { "thousand", "million", "billion" };

		// A word that is a number, with any punctuation around it kept as it is: "(1,234.5)," or "-7:".
		// Words that mix letters and digits, such as F16 or 12:30, are left for the speech engine.
		// Commas are allowed only as thousands separators (1,234), so "1," is the number 1 followed by a comma.
		private static readonly Regex numberWord = new Regex(@"^(?<pre>[\p{P}\p{S}-[\-]]*)(?<num>-?(?:[0-9]{1,3}(?:,[0-9]{3})+|[0-9]+)(?:\.[0-9]+)?)(?<post>[\p{P}\p{S}]*)$", RegexOptions.CultureInvariant);

		/// <summary>
		/// Writes out every number in the text as words. Anything it can't read as a number is left exactly as it
		/// was; it never throws, because speech must never crash the game.
		/// </summary>
		public static String expand(String text)
		{
			if (String.IsNullOrEmpty(text))
				return text ?? "";
			StringBuilder res = new StringBuilder();
			foreach (String word in text.Split(' '))
			{
				String s = word;
				Match m = numberWord.Match(word);
				if (m.Success)
				{
					String words = toWords(m.Groups["num"].Value.Replace(",", ""));
					if (words != null)
						s = m.Groups["pre"].Value + words + m.Groups["post"].Value;
				}
				res.Append(s).Append(' ');
			}
			return res.ToString();
		}

		/// <summary>
		/// "1234.5" becomes "one thousand two hundred thirty four point five". Returns null for anything that isn't
		/// plain digits (with an optional minus sign and decimal point) or is too big to say.
		/// </summary>
		public static String toWords(String value)
		{
			if (!Regex.IsMatch(value ?? "", @"^-?[0-9]+(\.[0-9]+)?$", RegexOptions.CultureInvariant))
				return null;
			bool negative = value.StartsWith("-");
			if (negative)
				value = value.Substring(1);
			int thePoint = value.IndexOf('.');
			String number = (thePoint > -1) ? value.Substring(0, thePoint) : value;
			String fraction = (thePoint > -1) ? value.Substring(thePoint + 1) : "";
			number = number.TrimStart('0');
			if (number.Length == 0)
				number = "0";
			if (number.Length > 3 * (thousands.Length + 1))
				return null; // Past the billions: let the speech engine read it.
			int triplets = number.Length / 3;
			int mostSig = number.Length % 3;
			String res = "";
			for (int i = 0; i < triplets; i++)
			{
				String triplet = getTriple(number.Substring(number.Length - 3 * i - 3, 3));
				if (triplet.Length == 0)
					continue; // 1,000,005: no "zero thousand"
				if (i > 0)
					triplet += " " + thousands[i - 1];
				res = res.Length == 0 ? triplet : triplet + " " + res;
			}
			if (mostSig > 0)
			{
				String triplet = getTriple(number.Substring(0, mostSig));
				if (triplets > 0)
					triplet += " " + thousands[triplets - 1];
				res = res.Length == 0 ? triplet : triplet + " " + res;
			}
			if (res.Length == 0)
				res = "zero";
			if (thePoint > -1)
			{
				res += " point";
				foreach (char c in fraction)
					res += " " + digitWord(c - '0');
			}
			if (negative)
				res = "negative " + res;
			return res;
		}

		private static String digitWord(int d)
		{
			return d == 0 ? "zero" : digits[d - 1];
		}

		// Up to three digits; "" for 000.
		private static String getTriple(String number)
		{
			int n = Int32.Parse(number);
			if (number.Length < 3 && n == 0)
				return "zero";
			StringBuilder res = new StringBuilder();
			if (n >= 100)
			{
				res.Append(digits[n / 100 - 1]).Append(" hundred");
				n %= 100;
			}
			if (n >= 20)
			{
				if (res.Length > 0)
					res.Append(' ');
				res.Append(tens[n / 10 - 2]);
				n %= 10;
			}
			if (n > 0)
			{
				if (res.Length > 0)
					res.Append(' ');
				res.Append(digits[n - 1]);
			}
			return res.ToString();
		}
	}
}
