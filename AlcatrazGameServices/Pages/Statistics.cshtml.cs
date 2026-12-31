using Alcatraz.Context;
using Alcatraz.Context.Entities;
using DSFServices.DDL.Models;
using DSFServices.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Alcatraz.GameServices.Pages
{
	public class StatisticsModel : PageModel
	{
		public record PlayerRow(int Rank, string PlayerNickname, string[] Values);

		const int PageSize = 20;
		const int OverallBoard = 12;

		// Names as the game shows them
		public static readonly Dictionary<int, string> OnlineModes = new()
		{
			[OverallBoard] = "Overall",
			[2] = "Tag",
			[3] = "Takedown",
			[4] = "Trailblazer",
			[5] = "Capture the Flag",
			[6] = "Relay Race",
			[7] = "Blitz",
			[8] = "Sprint GP",
			[9] = "Shift Race",
			[10] = "Classic Race",
			[11] = "Team Rush",
			[13] = "Checkpoint Rush",
		};

		public static readonly Dictionary<int, string> Challenges = new()
		{
			[76] = "Adrenaline Junkie",
			[56] = "Bel Viaggio",
			[36] = "Bite the Bullet",
			[74] = "Black and Blue",
			[72] = "Blast from the Past",
			[54] = "Cannon",
			[29] = "City-Hall Sprint",
			[60] = "Classic Race",
			[79] = "Danger Signs",
			[58] = "Downtown Cruisin'",
			[32] = "Dragon Smoke",
			[48] = "Driven",
			[81] = "Faszination",
			[50] = "Freeway Face-Off",
			[35] = "Golden Gates",
			[31] = "Gone!",
			[27] = "La Connexion",
			[61] = "Legal Troubles",
			[69] = "Mass Chase",
			[83] = "Not in Stockholm Any More",
			[66] = "Relay Race",
			[68] = "Russian Hill Racers",
			[75] = "School's Out",
			[38] = "Side-Tracked",
			[62] = "Smoking Allowed",
			[44] = "Smokie Trail",
			[77] = "Special Delivery",
			[42] = "Speeding Ticket",
			[47] = "Stratosphere",
			[51] = "Survival",
			[64] = "Tanner's Day Off",
			[71] = "Taxi!",
			[78] = "Underpass",
			[85] = "Vanishing Chance",
			[33] = "White Stripe",
			[40] = "Yeehaw!",
		};

		readonly MainDbContext _dbContext;

		public StatisticsModel(MainDbContext dbContext)
		{
			_dbContext = dbContext;
		}

		public int NumRegisteredUsers { get; set; }
		public int NumPlayersOnline { get; set; }

		public int Board { get; set; }
		public int Column { get; set; }
		public string SearchStats { get; set; }

		public StatisticDesc[] Columns { get; set; }
		public PlayerRow[] Players { get; set; }
		public int NumPages { get; set; }
		public int CurPage { get; set; }

		public void OnGet(int board = OverallBoard, int column = 1, int p = 1, string search = "")
		{
			NumRegisteredUsers = _dbContext.Users.Count();
			NumPlayersOnline = QNetZ.NetworkPlayers.Players.Count;

			SearchStats = search?.Trim() ?? "";
			Board = OnlineModes.ContainsKey(board) || Challenges.ContainsKey(board) ? board : OverallBoard;
			Columns = SeedStatistics.AllStatisticDescriptions
				.Where(x => x.statBoard == Board && IsRanked(x) || Board == OverallBoard && x.statName is "XP" or "MP_LEVEL")
				.OrderByDescending(IsRanked)
				.ToArray();
			Column = Columns.Any(x => IsRanked(x) && x.statInBoardId == column) ? column : 1;

			// search does not change ranks
			var ranking = Leaderboard.GetRanking(_dbContext, Board, Column)
				.Where(x => x.PlayerNickName?.Contains(SearchStats, StringComparison.OrdinalIgnoreCase) == true)
				.ToArray();

			NumPages = Math.Max((ranking.Length + PageSize - 1) / PageSize, 1);
			CurPage = Math.Clamp(p, 1, NumPages);

			var page = ranking.Skip((CurPage - 1) * PageSize).Take(PageSize).ToArray();

			var playerIds = page.Select(x => x.PlayerId).ToArray();
			var boardIds = Columns.Select(x => x.statBoard).Distinct().ToArray();
			var columnIds = Columns.Select(x => x.statInBoardId).Distinct().ToArray();

			var boards = _dbContext.PlayerStatisticBoards
				.AsNoTracking()
				.Include(x => x.Values.Where(v => columnIds.Contains(v.PropertyId)))
				.Where(x => playerIds.Contains(x.PlayerId) && boardIds.Contains(x.BoardId))
				.OrderBy(x => x.Id)
				.ToLookup(x => (x.PlayerId, x.BoardId));

			Players = page.Select(x => new PlayerRow(x.Rank, x.PlayerNickName, Columns
				.Select(desc => Format(desc, IsActive(desc) ? x.Value : GetValue(boards[(x.PlayerId, desc.statBoard)].FirstOrDefault(), desc)))
				.ToArray())).ToArray();
		}

		public static bool IsRanked(StatisticDesc desc) => desc.statRankingOrder != RankingOrder.NotRanked;

		public bool IsActive(StatisticDesc desc) => desc.statBoard == Board && desc.statInBoardId == Column;

		public static string GetTitle(StatisticDesc desc)
		{
			if (Challenges.ContainsKey(desc.statBoard))
			{
				return desc.statBoard switch
				{
					32 or 62 => "Points",
					51 or 76 => "Time survived",
					79 => "Time left",
					_ => "Time"
				};
			}

			if (desc.statName == "MP_LEVEL")
				return "Level";

			// these are points for attack and defense
			if (desc.statName == "Rushdown Objectives Destroyed")
				return "Objective Score";

			// "Tag Score", "Tag Time Tagged": all columns start with the name of the mode
			var score = SeedStatistics.AllStatisticDescriptions.First(x => x.statBoard == desc.statBoard && x.statInBoardId == 1).statName;
			return IsRanked(desc) ? desc.statName[(score.LastIndexOf(' ') + 1)..] : desc.statName;
		}

		static double GetValue(PlayerStatisticsBoard board, StatisticDesc desc)
		{
			var value = board?.Values.FirstOrDefault(x => x.PropertyId == desc.statInBoardId);
			return value == null ? 0 : JsonConvert.DeserializeObject<StatisticValueVariant>(value.ValueJSON).GetAsFloat();
		}

		static string Format(StatisticDesc desc, double value)
		{
			if (GetTitle(desc).StartsWith("Time"))
			{
				// online modes count seconds, challenges count hundredths of a second
				if (OnlineModes.ContainsKey(desc.statBoard))
					return $"{(int)value / 3600}h {(int)value / 60 % 60}m {(int)value % 60}s";

				var time = TimeSpan.FromMilliseconds(value * 10);
				return string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalMinutes}:{time:ss\\.ff}");
			}

			return value.ToString(desc.statType == VariantType.int32 ? "N0" : "0.00", CultureInfo.InvariantCulture);
		}
	}
}
