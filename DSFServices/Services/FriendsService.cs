using Alcatraz.Context.Entities;
using DSFServices.DDL.Models;
using Microsoft.EntityFrameworkCore;
using QNetZ;
using QNetZ.Attributes;
using QNetZ.DDL;
using QNetZ.Interfaces;
using RDVServices;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DSFServices.Services
{
	/// <summary>
	/// User friends service
	/// </summary>
	[RMCService(RMCProtocolId.FriendsService)]
	public class FriendsService : RMCServiceBase
	{
		[RMCMethod(1)]
		public void AddFriend()
		{
			UNIMPLEMENTED();
		}

		[RMCMethod(2)]
		public RMCResult AddFriendByName(string strPlayerName, uint uiDetails, string strMessage)
		{
			bool result = false;
			var plInfo = Context.Client.PlayerInfo;
			var myUserPid = plInfo.PID;

			using (var db = DBHelper.GetDbContext())
			{
				var foundUser = db.Users
					.AsNoTracking()
					.Where(x => x.Id != myUserPid)
					.FirstOrDefault(x => x.PlayerNickName == strPlayerName);

				if (foundUser != null)
				{
					var existingRequest = Friendship.Find(db, myUserPid, foundUser.Id);

					// both players want to be friends
					if (existingRequest?.ByRelationShip == Friendship.Request && existingRequest.User2Id == myUserPid)
						return Result(new { retVal = Friendship.Accept(db, myUserPid, foundUser.Id) });

					if (existingRequest != null)
						return Result(new { retVal = false });

					db.UserRelationships.Add(new UserRelationship { 
						Details = uiDetails,
						User1Id = myUserPid,
						User2Id = foundUser.Id,
						ByRelationShip = Friendship.Request
					});
					db.SaveChanges();
					
					result = true;

					Friendship.Notify(foundUser.Id, myUserPid, 2, strMessage);
				}
			}

			return Result(new { retVal = result });
		}

		[RMCMethod(3)]
		public void AddFriendWithDetails()
		{
			UNIMPLEMENTED();
		}

		[RMCMethod(4)]
		public void AddFriendByNameWithDetails()
		{
			UNIMPLEMENTED();
		}

		[RMCMethod(5)]
		public RMCResult AcceptFriendship(uint uiPlayer)
		{
			using (var db = DBHelper.GetDbContext())
			{
				return Result(new { retVal = Friendship.Accept(db, Context.Client.PlayerInfo.PID, uiPlayer) });
			}
		}

		[RMCMethod(6)]
		public RMCResult DeclineFriendship(uint uiPlayer)
		{
			using (var db = DBHelper.GetDbContext())
			{
				Friendship.Decline(db, Context.Client.PlayerInfo.PID, uiPlayer);
			}

			return Result(new { retVal = true });
		}

		[RMCMethod(7)]
		public void BlackList()
		{
			UNIMPLEMENTED();
		}

		[RMCMethod(8)]
		public void BlackListByName()
		{
			UNIMPLEMENTED();
		}

		[RMCMethod(9)]
		public RMCResult ClearRelationship(uint uiPlayer)
		{
			var myUserPid = Context.Client.PlayerInfo.PID;

			using (var db = DBHelper.GetDbContext())
			{
				var relationship = Friendship.Find(db, myUserPid, uiPlayer);

				if (relationship != null)
					Friendship.Remove(db, relationship, myUserPid, uiPlayer);

				return Result(new { retVal = relationship != null });
			}
		}

		[RMCMethod(10)]
		public void UpdateDetails()
		{
			UNIMPLEMENTED();
		}

		[RMCMethod(11)]
		public void GetList()
		{
			UNIMPLEMENTED();
		}

		[RMCMethod(12)]
		public RMCResult GetDetailedList(byte byRelationship, bool bReversed)
		{
#if false
			IEnumerable<FriendData> result;

			var plInfo = Context.Client.Info;
			var myUserPid = plInfo.PID;
			
			using (var db = DBHelper.GetDbContext())
			{
				var relations = db.UserRelationships
					.Include(x => x.User1)
					.Include(x => x.User2)
					.AsNoTracking()
					.Where(x => x.User1Id == myUserPid || x.User2Id == myUserPid)
					.Where(x => x.ByRelationShip == byRelationship)
					.Select(x => x.User2Id == myUserPid ?
						new UserRelationship
						{  // swap list
							User1Id = x.User2Id,
							User1 = x.User2,
							User2Id = x.User1Id,
							User2 = x.User1,
						} : x);

				if (bReversed) // hmmmm
					relations = relations.Reverse();

				// complete the list
				result = relations.Select(x =>
					new FriendData()
					{
						m_pid = x.User2Id,
						m_strName = x.User2.PlayerNickName,
						m_strStatus = "",
						m_uiDetails = x.Details,
						m_byRelationship = (byte)x.ByRelationShip
					}).ToArray();
			}
#else
			// is that always has to be empty?
			var result = new List<FriendData>();
#endif
			return Result(result);
		}

		[RMCMethod(13)]
		public RMCResult GetRelationships(int offset, int size)
		{
			// friends screen of the game has no room for more than 100
			// before Alcatraz loader 3 the game runs out of memory and crashes much earlier
			var maxFriends = Context.Client.PlayerInfo.LoaderVersion >= 3 ? 100 : 15;

			var onlinePlayerIds = NetworkPlayers.Players.Select(x => x.PID).ToHashSet();

			var result = new RelationshipsResult();

			var myUserPid = Context.Client.PlayerInfo.PID;
			using (var db = DBHelper.GetDbContext())
			{
				var relations = db.UserRelationships
					.Include(x => x.User1)
					.Include(x => x.User2)
					.AsNoTracking()
					.Where(x => x.User1Id == myUserPid || x.User2Id == myUserPid);

				//result.uiTotalCount = (uint)size;
				result.uiTotalCount = (uint)relations.Count();

				// do not show sent pending relationships
				relations = relations.Where(x => !(x.ByRelationShip == 3 && x.User1Id == myUserPid));

				// DO NOT apply pagination, it doesn't even work
				// friend requests go first, then players that currently online
				var relationsPage = relations.ToArray()
					.OrderByDescending(x => x.ByRelationShip == Friendship.Request)
					.ThenByDescending(x => onlinePlayerIds.Contains((x.User1Id == myUserPid) ? x.User2Id : x.User1Id))
					.Take(maxFriends);

				result.lstRelationshipsList = relationsPage.Select(x =>
					{
						var swap = x.User1Id == myUserPid;
						var res = new RelationshipData()
						{
							m_pid = swap ? x.User2Id : x.User1Id,
							m_strName = swap ? x.User2.PlayerNickName : x.User1.PlayerNickName,
							m_byStatus = (byte)(onlinePlayerIds.Contains(swap ? x.User2Id : x.User1Id) ? 1 : 0),
							m_uiDetails = x.Details,
							m_byRelationship = (byte)x.ByRelationShip
						};
						return res;
					});

			}

			return Result(result);
		}
	}
}
