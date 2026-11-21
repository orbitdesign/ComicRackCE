using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ComicRackLite
{
	internal enum PageLayout
	{
		Single,
		TwoPages,
		TwoPagesAdaptive
	}

	internal enum FitMode
	{
		FitAll,
		FitWidth,
		FitHeight,
		Original
	}

	internal enum ThemeChoice
	{
		FollowComicRack,
		Light,
		Dark
	}

	/// <summary>
	/// Lite's choices (ComicRackLite.ini) and the page each book was left at (ComicRackLite.books.txt), both in ComicRack's
	/// settings folder (%APPDATA%\cYo\ComicRack Community Edition). ComicRack reads the books file too (ComicRack 1.189,
	/// LiteProgress): a book read in Lite shows in its library at the page reached. A line is
	/// "page|time (UTC ticks)|pictures|last picture shown|path", pictures counted from 0; Lite 1.6 and before wrote "page|time|path".
	/// </summary>
	internal sealed class LiteSettings
	{
		public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "cYo", "ComicRack Community Edition");

		private static readonly string IniFile = Path.Combine(Folder, "ComicRackLite.ini");

		private static readonly string BooksFile = Path.Combine(Folder, "ComicRackLite.books.txt");

		private const int MaxBooks = 2000;

		public Rectangle Bounds = Rectangle.Empty;

		public bool Maximized;

		public PageLayout Layout = PageLayout.Single;

		public bool RightToLeft;

		public FitMode Fit = FitMode.FitAll;

		public bool OnlyFitOversized;

		public ThemeChoice Theme = ThemeChoice.FollowComicRack;

		public bool ToolbarVisible = true;

		public bool ClickTurnsPages;

		/// <summary>Lay ComicRack's paper texture over the pages (when ComicRack has one).</summary>
		public bool PaperTexture = true;

		/// <summary>The page turn effect (Lite 1.4); none by default.</summary>
		public PageEffect PageEffect = PageEffect.None;

		/// <summary>How much the page curl bends the page (Lite 1.6).</summary>
		public CurlAmount CurlAmount = CurlAmount.More;

		public string LastFolder = "";

		private sealed class BookEntry
		{
			public int Page;

			public long When;

			public int Count;

			public int Last;
		}

		private Dictionary<string, BookEntry> books;

		private bool booksChanged;

		public static LiteSettings Load()
		{
			LiteSettings s = new LiteSettings();
			try
			{
				if (File.Exists(IniFile))
				{
					foreach (string line in File.ReadAllLines(IniFile))
					{
						int eq = line.IndexOf('=');
						if (eq > 0)
						{
							s.Set(line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim());
						}
					}
				}
			}
			catch (Exception)
			{
			}
			return s;
		}

		private void Set(string key, string value)
		{
			switch (key)
			{
				case "Bounds":
				{
					int[] n = value.Split(',').Select((string v) => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) ? x : 0).ToArray();
					if (n.Length == 4 && n[2] > 200 && n[3] > 150)
					{
						Bounds = new Rectangle(n[0], n[1], n[2], n[3]);
					}
					break;
				}
				case "Maximized":
					Maximized = value == "1";
					break;
				case "Layout":
					Enum.TryParse(value, out Layout);
					break;
				case "RightToLeft":
					RightToLeft = value == "1";
					break;
				case "Fit":
					Enum.TryParse(value, out Fit);
					break;
				case "OnlyFitOversized":
					OnlyFitOversized = value == "1";
					break;
				case "Theme":
					Enum.TryParse(value, out Theme);
					break;
				case "Toolbar":
					ToolbarVisible = value != "0";
					break;
				case "CurlAmount":
					Enum.TryParse(value, out CurlAmount);
					break;
				case "PageEffect":
					Enum.TryParse(value, out PageEffect);
					break;
				case "PaperTexture":
					PaperTexture = value != "0";
					break;
				case "ClickTurnsPages":
					ClickTurnsPages = value == "1";
					break;
				case "LastFolder":
					LastFolder = value;
					break;
			}
		}

		public void Save()
		{
			try
			{
				Directory.CreateDirectory(Folder);
				StringBuilder sb = new StringBuilder();
				sb.AppendLine("; ComicRack Lite settings");
				sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "Bounds={0},{1},{2},{3}", Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height));
				sb.AppendLine("Maximized=" + (Maximized ? "1" : "0"));
				sb.AppendLine("Layout=" + Layout);
				sb.AppendLine("RightToLeft=" + (RightToLeft ? "1" : "0"));
				sb.AppendLine("Fit=" + Fit);
				sb.AppendLine("OnlyFitOversized=" + (OnlyFitOversized ? "1" : "0"));
				sb.AppendLine("Theme=" + Theme);
				sb.AppendLine("Toolbar=" + (ToolbarVisible ? "1" : "0"));
				sb.AppendLine("ClickTurnsPages=" + (ClickTurnsPages ? "1" : "0"));
				sb.AppendLine("PaperTexture=" + (PaperTexture ? "1" : "0"));
				sb.AppendLine("PageEffect=" + PageEffect);
				sb.AppendLine("CurlAmount=" + CurlAmount);
				sb.AppendLine("LastFolder=" + LastFolder);
				File.WriteAllText(IniFile, sb.ToString());
				SaveBooks();
			}
			catch (Exception)
			{
			}
		}

		/// <summary>Dark when the choice says so; "Follow ComicRack" reads ComicRack's own theme from its Config.xml.</summary>
		public bool IsDark()
		{
			switch (Theme)
			{
				case ThemeChoice.Dark:
					return true;
				case ThemeChoice.Light:
					return false;
			}
			try
			{
				string config = File.ReadAllText(Path.Combine(Folder, "Config.xml"));
				Match theme = Regex.Match(config, "<Theme>\\s*(\\w+)\\s*</Theme>");
				if (theme.Success)
				{
					return theme.Groups[1].Value.Equals("Dark", StringComparison.OrdinalIgnoreCase);
				}
				return Regex.IsMatch(config, "<DarkMode>\\s*true\\s*</DarkMode>", RegexOptions.IgnoreCase);
			}
			catch (Exception)
			{
				return false;
			}
		}

		private void LoadBooks()
		{
			if (books != null)
			{
				return;
			}
			books = new Dictionary<string, BookEntry>(StringComparer.OrdinalIgnoreCase);
			try
			{
				if (!File.Exists(BooksFile))
				{
					return;
				}
				foreach (string line in File.ReadAllLines(BooksFile))
				{
					string[] parts = line.Split(new[] { '|' }, 5);
					if (parts.Length < 3 || !int.TryParse(parts[0], out int page) || !long.TryParse(parts[1], out long when))
					{
						continue;
					}
					if (parts.Length == 5 && int.TryParse(parts[2], out int count) && int.TryParse(parts[3], out int last))
					{
						books[parts[4]] = new BookEntry { Page = page, When = when, Count = count, Last = last };
					}
					else
					{
						//Lite 1.6 and before: page|time|path
						books[line.Split(new[] { '|' }, 3)[2]] = new BookEntry { Page = page, When = when, Count = 0, Last = page };
					}
				}
			}
			catch (Exception)
			{
			}
		}

		/// <summary>The page the book was left at, or -1.</summary>
		public int GetPage(string path)
		{
			LoadBooks();
			return books.TryGetValue(path, out BookEntry v) ? v.Page : -1;
		}

		/// <summary>Notes the spread shown: its first picture (where the book opens again), the book's picture count and the last picture shown.</summary>
		public void SetPage(string path, int page, int count, int last)
		{
			LoadBooks();
			books[path] = new BookEntry { Page = page, When = DateTime.UtcNow.Ticks, Count = count, Last = last };
			booksChanged = true;
		}

		/// <summary>
		/// Writes the books file when a page was noted since (Lite 1.7: soon after each page turn, so a ComicRack that is running
		/// shows the page in its library). The file is written whole and then put in place, so ComicRack never reads half of it.
		/// </summary>
		public void SaveBooks()
		{
			if (!booksChanged || books == null)
			{
				return;
			}
			try
			{
				//another Lite window may have saved meanwhile: keep the newer entry of each book
				Dictionary<string, BookEntry> mine = books;
				books = null;
				LoadBooks();
				foreach (KeyValuePair<string, BookEntry> b in mine)
				{
					if (!books.TryGetValue(b.Key, out BookEntry other) || other.When < b.Value.When)
					{
						books[b.Key] = b.Value;
					}
				}
				IEnumerable<string> lines = books.OrderByDescending((KeyValuePair<string, BookEntry> b) => b.Value.When).Take(MaxBooks)
					.Select((KeyValuePair<string, BookEntry> b) => string.Join("|", b.Value.Page, b.Value.When, b.Value.Count, b.Value.Last, b.Key));
				Directory.CreateDirectory(Folder);
				string temp = BooksFile + ".tmp";
				File.WriteAllLines(temp, lines);
				if (File.Exists(BooksFile))
				{
					File.Replace(temp, BooksFile, null);
				}
				else
				{
					File.Move(temp, BooksFile);
				}
				booksChanged = false;
			}
			catch (Exception)
			{
				//the file is busy (ComicRack reading it): written again with the next page
			}
		}
	}
}
