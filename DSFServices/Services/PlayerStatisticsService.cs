using Alcatraz.Context;
using Alcatraz.Context.Entities;
using DSFServices.DDL.Models;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using QNetZ;
using QNetZ.Attributes;
using QNetZ.Interfaces;
using RDVServices;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DSFServices.Services
{
	[RMCService(RMCProtocolId.PlayerStatsService)]
	public class PlayerStatisticsService : RMCServiceBase
	{
		//public static List<StatisticsBoard> StatisticsBoards = new List<StatisticsBoard>();

		[RMCMethod(1)]
		public void PostTwitterMessage(string message)
		{
			UNIMPLEMENTED();
		}

		[RMCMethod(2)]
		public RMCResult WritePlayerStats(IEnumerable<StatisticWriteWithBoard> playerStats)
		{
			var playerId = Context.Client.PlayerInfo.PID;

			using (var db = DBHelper.GetDbContext())
			{
				foreach (var writeBoard in playerStats)
				{
					// Alcatraz loader sets the top bit if the game runs changed Lua scripts.
					// Such game saves only XP (1), lifetime totals (100) and last ranks (101)
					if (writeBoard.boardId < 0)
					{
						writeBoard.boardId &= int.MaxValue;

						if (writeBoard.boardId is not (1 or 100 or 101))
							continue;
					}

					var playerBoard = db.PlayerStatisticBoards
						.FirstOrDefault(x => x.PlayerId == playerId && x.BoardId == writeBoard.boardId);

					if (playerBoard == null)
					{
						playerBoard = SeedStatistics.GeneratePlayerBoard(writeBoard.boardId, playerId);
						db.Add(playerBoard);
						db.SaveChanges();
					}

					// avoid Client evaluation simply by converting it into int array
					var propertyIdsOnly = writeBoard.statisticList.Select(ws => (int)ws.propertyId).ToArray();

					var existingBoardValues = db.PlayerStatisticBoardValues
						.Where(x => propertyIdsOnly.Contains(x.PropertyId) && x.PlayerBoardId == playerBoard.Id)
						.ToArray();

					float newBoardScore = 0.0f;

					foreach (var writeStat in writeBoard.statisticList)
					{
						if (!Leaderboard.IsPossible(writeBoard.boardId, writeStat.value))
						{
							QLog.WriteLine(1, $"player {Context.Client.PlayerInfo.Name} sent impossible time {writeStat.value} for board {writeBoard.boardId}");
							continue;
						}

						var existingVariantJSON = existingBoardValues.FirstOrDefault(x => x.PropertyId == writeStat.propertyId);

						if(existingVariantJSON != null)
						{
							var valueToUpdate = new StatisticsBoardValue()
							{
								value = JsonConvert.DeserializeObject<StatisticValueVariant>(existingVariantJSON.ValueJSON),
								rankingCriterionIndex = (byte)existingVariantJSON.RankingCriterionIndex,
								scoreLostForNextSlice = JsonConvert.DeserializeObject<StatisticValueVariant>(existingVariantJSON.ScoreLostForNextSliceJSON),
								sliceScore = JsonConvert.DeserializeObject<StatisticValueVariant>(existingVariantJSON.SliceScoreJSON)
							};

							// Update variant value
							if (valueToUpdate.UpdateValueWithPolicy(writeStat.value, (StatisticPolicy)writeStat.writePolicy))
							{
								var statDesc = SeedStatistics.AllStatisticDescriptions.FirstOrDefault(x => x.statBoard == writeBoard.boardId && x.statInBoardId == writeStat.propertyId);
								QLog.WriteLine(2, $"player {Context.Client.PlayerInfo.Name} {statDesc.statName} ({writeBoard.boardId}:{writeStat.propertyId}) changed to '{writeStat.value.ToString()}' with policy {(StatisticPolicy)writeStat.writePolicy}");
							}

							newBoardScore += (float)valueToUpdate.value.GetAsFloat();

							// put back the values
							existingVariantJSON.RankingCriterionIndex = valueToUpdate.rankingCriterionIndex;
							existingVariantJSON.ValueJSON = JsonConvert.SerializeObject(valueToUpdate.value);
							existingVariantJSON.ScoreLostForNextSliceJSON = JsonConvert.SerializeObject(valueToUpdate.scoreLostForNextSlice);
							existingVariantJSON.SliceScoreJSON = JsonConvert.SerializeObject(valueToUpdate.sliceScore);

							continue;
						}

						QLog.WriteLine(1, $"WARNING: stats property id ({writeBoard.boardId}:{writeStat.propertyId}) was not found, creating new one...");

						var newBoardValue = SeedStatistics.GetStatisticBoardValueByPropertyId(writeBoard.boardId, writeStat.propertyId);
						if(newBoardValue != null)
						{
							newBoardValue.value = writeStat.value;

							var newVariantJSON = new PlayerStatisticsBoardValue()
							{
								PlayerBoardId = playerBoard.Id,
								PropertyId = writeStat.propertyId,
								RankingCriterionIndex = newBoardValue.rankingCriterionIndex,
								ValueJSON = JsonConvert.SerializeObject(newBoardValue.value),
								ScoreLostForNextSliceJSON = JsonConvert.SerializeObject(newBoardValue.scoreLostForNextSlice),
								SliceScoreJSON = JsonConvert.SerializeObject(newBoardValue.sliceScore)
							};

							db.PlayerStatisticBoardValues.Add(newVariantJSON);
						}
						else
						{
							QLog.WriteLine(1, $"WARNING: UNKNOWN stats property id ({writeBoard.boardId}:{writeStat.propertyId})");
						}
					}

					playerBoard.LastUpdate = DateTime.UtcNow;
					playerBoard.Score = newBoardScore;
				}

				db.SaveChanges();
			}

			return Error(0);
		}

		[RMCMethod(3)]
		public void WritePlayerStatsWithFriendsComparison(IEnumerable<StatisticWriteWithBoard> playerStats, List<uint> playerPIDs)
		{
			UNIMPLEMENTED();
		}

		[RMCMethod(4)]
		public RMCResult ReadPlayerStats(IEnumerable<StatisticData> data, List<uint> playerIds)
		{
			var playerStats = new List<ScoreListRead>();

			// friends list reads 3 values per player, game has room for 47 of them and crashes when there are more
			// Alcatraz loader 2 fixes that
			var maxPlayers = Context.Client.PlayerInfo.LoaderVersion >= 2 ? 100 : 15;

			using var db = DBHelper.GetDbContext();

			foreach (var playerId in playerIds.Take(maxPlayers))
			{
				var player = db.Users.Find(playerId);

				if (player == null)
					continue;

				var scoreListRead = new ScoreListRead()
				{
					pid = playerId,
					pname = player.PlayerNickName
				};
				playerStats.Add(scoreListRead);

				foreach (var statReqData in data)
				{
					var playerBoard = db.PlayerStatisticBoards
						.Include(x => x.Values)
						.FirstOrDefault(x => x.PlayerId == playerId && x.BoardId == statReqData.boardId);

					playerBoard ??= SeedStatistics.GeneratePlayerBoard(statReqData.boardId, playerId);

					var readBoardValue = new StatisticReadValueByBoard()
					{
						boardId = playerBoard.BoardId,
						lastUpdate = playerBoard.LastUpdate,
						rank = playerBoard.Rank,
						score = playerBoard.Score,
					};

					readBoardValue.scores = playerBoard.Values.Where(x => statReqData.propertyIds.Contains(x.PropertyId)).Select(x => new StatisticReadValue()
					{
						propertyId = (byte)x.PropertyId,
						value = JsonConvert.DeserializeObject<StatisticValueVariant>(x.ValueJSON),
						rankingCriterionIndex = (byte)x.RankingCriterionIndex,
						scoreLostForNextSlice = JsonConvert.DeserializeObject<StatisticValueVariant>(x.ScoreLostForNextSliceJSON),
						sliceScore = JsonConvert.DeserializeObject<StatisticValueVariant>(x.SliceScoreJSON)
					}).ToArray();

					scoreListRead.scoresByBoard.Add(readBoardValue);
				}
			}

			return Result(playerStats);
		}

		[RMCMethod(5)]
		public RMCResult ReadStatsLeaderboardByRange(int boardId, int columnId, int rankStart, int numRows, int filterId, int filterValue)
		{
			using var db = DBHelper.GetDbContext();

			var ranking = Leaderboard.GetRanking(db, boardId, columnId);
			var page = ranking.Skip(rankStart - 1).Take(numRows);

			return Result(new { a = ReadRows(db, page, boardId), b = (uint)ranking.Count });
		}

		[RMCMethod(8)]
		public RMCResult ReadStatsLeaderboardByPIDs(IEnumerable<LeaderboardData> dataList, List<uint> playerPIDs)
		{
			using var db = DBHelper.GetDbContext();

			// game asks for one board at a time
			var data = dataList.First();

			var ranking = Leaderboard.GetRanking(db, data.boardId, data.columnId);
			var rows = ReadRows(db, ranking.Where(x => playerPIDs.Contains(x.PlayerId)), data.boardId);

			return Result(new { a = rows, b = (uint)rows.Count });
		}

		// Reference results, game estimates the rank of a local result between them
		[RMCMethod(10)]
		public RMCResult ReadStatsLeaderboardKeyRanks(int boardId, int columnId)
		{
			const int maxKeyRanks = 25;

			using var db = DBHelper.GetDbContext();

			var ranking = Leaderboard.GetRanking(db, boardId, columnId);
			var numKeyRanks = Math.Min(ranking.Count, maxKeyRanks);

			// always has the first and the last one
			var keyRanks = Enumerable.Range(0, numKeyRanks)
				.Select(i => ranking[i * (ranking.Count - 1) / Math.Max(numKeyRanks - 1, 1)]);

			return Result(ReadRows(db, keyRanks, boardId));
		}

		private static List<ScoreListRead> ReadRows(MainDbContext db, IEnumerable<LeaderboardEntry> entries, int boardId)
		{
			var page = entries.ToArray();
			var boardIds = page.Select(x => x.PlayerBoardId).ToArray();
			var boards = db.PlayerStatisticBoards
				.Include(x => x.Values)
				.Where(x => boardIds.Contains(x.Id))
				.ToDictionary(x => x.Id);

			return page.Select(x => new ScoreListRead()
			{
				pid = x.PlayerId,
				pname = x.PlayerNickName,
				scoresByBoard = new[]
				{
					new StatisticReadValueByBoard()
					{
						boardId = boardId,
						rank = x.Rank,
						score = (float)x.Value,
						lastUpdate = boards[x.PlayerBoardId].LastUpdate,
						scores = Leaderboard.GetColumns(boards[x.PlayerBoardId])
					}
				}
			}).ToList();
		}
	}
}
