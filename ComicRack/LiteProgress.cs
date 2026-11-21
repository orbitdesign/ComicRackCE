using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;
using cYo.Projects.ComicRack.Engine;

namespace cYo.Projects.ComicRack.Viewer
{
	/// <summary>
	/// Pages read in ComicRack Lite show in the library (1.189). Lite writes the page each book was left at to
	/// ComicRackLite.books.txt (a moment after each page turn); ComicRack reads it when it starts and whenever it changes, and a
	/// book of the library read in Lite since it was last opened in ComicRack gets Lite's page as its current page, its last page
	/// read (never lowered), its opened time and, for a new reading, one more opening. A book open in ComicRack's own reader is
	/// left to it. Lite's lines: "page|time (UTC ticks)|pictures|last picture shown|path", pictures counted from 0.
	/// </summary>
	public sealed class LiteProgress : IDisposable
	{
		/// <summary>Lite's folder (always the user's ComicRack folder in AppData, whatever folder ComicRack itself uses).</summary>
		private static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "cYo", "ComicRack Community Edition");

		private const string FileName = "ComicRackLite.books.txt";

		/// <summary>A reading in Lite this long after the last opening counts as another opening.</summary>
		private static readonly TimeSpan NewReading = TimeSpan.FromMinutes(30);

		private readonly NavigatorManager openBooks;

		private readonly FileSystemWatcher watcher;

		private readonly Timer settle = new Timer { Interval = 700 };

		private long applied;

		/// <summary>Where the books are found: the library (a test hands in a collection of its own).</summary>
		private Func<ComicBookCollection> library = () => Program.Database?.Books;

		private LiteProgress(Control owner, NavigatorManager openBooks)
		{
			this.openBooks = openBooks;
			settle.Tick += delegate
			{
				settle.Stop();
				Apply();
			};
			try
			{
				Directory.CreateDirectory(Folder);
				watcher = new FileSystemWatcher(Folder, FileName)
				{
					NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
					SynchronizingObject = owner
				};
				FileSystemEventHandler changed = delegate
				{
					settle.Stop();
					settle.Start();
				};
				watcher.Changed += changed;
				watcher.Created += changed;
				watcher.Renamed += (object s, RenamedEventArgs e) => changed(s, e);
				watcher.EnableRaisingEvents = true;
			}
			catch (Exception)
			{
				watcher = null;
			}
		}

		/// <summary>Applies what Lite read since and keeps following its file while ComicRack runs.</summary>
		public static LiteProgress Start(Control owner, NavigatorManager openBooks)
		{
			LiteProgress progress = new LiteProgress(owner, openBooks);
			progress.Apply();
			return progress;
		}

		private static List<string> ReadLines()
		{
			string path = Path.Combine(Folder, FileName);
			for (int attempt = 0; attempt < 3; attempt++)
			{
				try
				{
					if (!File.Exists(path))
					{
						return null;
					}
					//Lite puts a new file in place whole; sharing everything keeps it from ever waiting on ComicRack
					using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
					using (StreamReader r = new StreamReader(s, Encoding.UTF8))
					{
						List<string> lines = new List<string>();
						string line;
						while ((line = r.ReadLine()) != null)
						{
							lines.Add(line);
						}
						return lines;
					}
				}
				catch (IOException)
				{
					System.Threading.Thread.Sleep(50);
				}
				catch (Exception)
				{
					return null;
				}
			}
			return null;
		}

		/// <summary>Brings the library's books up to the pages read in Lite since they were last opened in ComicRack.</summary>
		public void Apply()
		{
			ComicBookCollection books = library();
			List<string> lines = ReadLines();
			if (books == null || lines == null)
			{
				return;
			}
			long newest = applied;
			foreach (string line in lines)
			{
				try
				{
					string[] parts = line.Split(new[] { '|' }, 5);
					if (parts.Length < 3 || !int.TryParse(parts[0], out int page) || !long.TryParse(parts[1], out long ticks) || ticks <= applied)
					{
						continue;
					}
					int count = 0;
					int last = page;
					string file;
					if (parts.Length == 5 && int.TryParse(parts[2], out count) && int.TryParse(parts[3], out last))
					{
						file = parts[4];
					}
					else
					{
						file = line.Split(new[] { '|' }, 3)[2];
						count = 0;
						last = page;
					}
					newest = Math.Max(newest, ticks);
					ComicBook book = books.FindItemByFile(file);
					if (book == null || (openBooks != null && openBooks.IsOpen(book)))
					{
						continue;
					}
					DateTime read = new DateTime(ticks, DateTimeKind.Utc).ToLocalTime();
					if (book.OpenedTime >= read)
					{
						continue;       //read in ComicRack since: its own page stands
					}
					if (book.PageCount <= 0 && count > 0)
					{
						book.PageCount = count;
					}
					bool newReading = book.OpenedTime == DateTime.MinValue || read - book.OpenedTime >= NewReading;
					int current = ToPage(book, page);
					int furthest = ToPage(book, Math.Max(page, last));
					book.CurrentPage = current;
					if (furthest > book.LastPageRead)
					{
						book.LastPageRead = furthest;
					}
					book.OpenedTime = read;
					if (newReading)
					{
						book.OpenedCount++;
					}
				}
				catch (Exception)
				{
					//one odd line is passed over
				}
			}
			applied = newest;
		}

		/// <summary>The book's page for Lite's picture number (a book can have its pages put in another order in ComicRack).</summary>
		private static int ToPage(ComicBook book, int image)
		{
			int page = image;
			try
			{
				page = book.TranslateImageIndexToPage(image);
			}
			catch (Exception)
			{
			}
			if (page < 0)
			{
				page = image;
			}
			return book.PageCount > 0 ? Math.Min(page, book.PageCount - 1) : page;
		}

		public void Dispose()
		{
			settle.Stop();
			settle.Dispose();
			if (watcher != null)
			{
				watcher.EnableRaisingEvents = false;
				watcher.Dispose();
			}
		}
	}
}
