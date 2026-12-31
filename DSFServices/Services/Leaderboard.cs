using Alcatraz.Context;
using Alcatraz.Context.Entities;
using DSFServices.DDL.Models;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DSFServices.Services
{
	public record LeaderboardEntry(int Rank, uint PlayerId, string PlayerNickName, double Value, uint PlayerBoardId);

	public static class Leaderboard
	{
		// Time to beat by board, 1/100 of a second. defaultBest from challengeprogression.lua of the game
		private static readonly Dictionary<int, int> ChallengeTargets = new()
		{
			[27] = 18000, [29] = 12000, [31] = 26000, [33] = 21000, [35] = 19000, [36] = 21000, [38] = 15000, [40] = 24000,
			[42] = 15000, [44] = 14000, [47] = 22000, [48] = 21000, [50] = 39000, [54] = 18000, [56] = 21000, [58] = 24000,
			[60] = 21000, [61] = 18000, [64] = 18000, [66] = 30000, [68] = 30000, [69] = 18000, [71] = 33000, [72] = 6000,
			[74] = 24000, [75] = 30000, [77] = 27000, [78] = 18000, [81] = 24000, [83] = 36000, [85] = 18000
		};

		// Cheats give a few seconds, broken profiles give days. Honest results are close to the target
		public static bool IsPossible(int boardId, StatisticValueVariant result)
		{
			const int hour = 60 * 60 * 100;

			return !ChallengeTargets.TryGetValue(boardId, out var target)
				|| result.GetAsFloat() >= target * 0.2 && result.GetAsFloat() <= hour;
		}

		// All players who have a result in this column, best first
		public static List<LeaderboardEntry> GetRanking(MainDbContext db, int boardId, int columnId)
		{
			var desc = SeedStatistics.AllStatisticDescriptions.FirstOrDefault(x => x.statBoard == boardId && x.statInBoardId == columnId);

			if (desc == null || desc.statRankingOrder == RankingOrder.NotRanked)
				return [];

			// zero is a valid number of losses, but not a time or a score of a challenge
			var zeroIsResult = desc.statWritePolicy == StatisticPolicy.Overwrite;
			var sign = desc.statRankingOrder == RankingOrder.Ascending ? 1 : -1;

			// Board without a date was never written by the game.
			// Value is a subquery because with a join SQLite goes through values of all boards, several times slower
			var results =
				from board in db.PlayerStatisticBoards
				join user in db.Users on board.PlayerId equals user.Id
				where board.BoardId == boardId && board.LastUpdate != default
				orderby board.Id
				select new
				{
					PlayerBoardId = board.Id,
					board.PlayerId,
					user.PlayerNickName,
					ValueJSON = board.Values.Where(x => x.PropertyId == columnId).Select(x => x.ValueJSON).FirstOrDefault()
				};

			return results.AsEnumerable()
				.Where(x => x.ValueJSON != null)
				.DistinctBy(x => x.PlayerId)
				.Select(x => (Row: x, Value: JsonConvert.DeserializeObject<StatisticValueVariant>(x.ValueJSON).GetAsFloat()))
				.Where(x => zeroIsResult || x.Value != 0)
				.OrderBy(x => x.Value * sign)
				.ThenBy(x => x.Row.PlayerId)
				.Select((x, i) => new LeaderboardEntry(i + 1, x.Row.PlayerId, x.Row.PlayerNickName, x.Value, x.Row.PlayerBoardId))
				.ToList();
		}

		// Game crashes when a column of the board is missing and compares numbers of different types as garbage,
		// so it always gets all columns and exactly in the declared type
		public static List<StatisticReadValue> GetColumns(PlayerStatisticsBoard board)
		{
			return SeedStatistics.AllStatisticDescriptions
				.Where(x => x.statBoard == board.BoardId)
				.Select(desc =>
				{
					var column = new StatisticsBoardValue(desc);
					var stored = board.Values.FirstOrDefault(x => x.PropertyId == desc.statInBoardId);

					if (stored != null)
					{
						var number = JsonConvert.DeserializeObject<StatisticValueVariant>(stored.ValueJSON).GetAsFloat();

						if (desc.statType == VariantType.int32)
							column.value.valueInt32 = (int)Math.Clamp(Math.Round(number), int.MinValue, int.MaxValue);
						else
							column.value.valueDouble = number;
					}

					return new StatisticReadValue((byte)desc.statInBoardId, column);
				})
				.ToList();
		}
	}
}
