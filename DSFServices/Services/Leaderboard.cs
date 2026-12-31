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
