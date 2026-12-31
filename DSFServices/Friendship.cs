using Alcatraz.Context;
using Alcatraz.Context.Entities;
using DSFServices.DDL.Models;
using System.Linq;

namespace DSFServices
{
	/// <summary>
	/// Friend requests, used by the game and by the site
	/// </summary>
	public static class Friendship
	{
		public const uint Friends = 1;
		public const uint Request = 3;	// User1 asks User2

		public static IQueryable<User> GetRequests(MainDbContext db, uint userId)
		{
			return db.UserRelationships
				.Where(x => x.User2Id == userId && x.ByRelationShip == Request)
				.Select(x => x.User1);
		}

		public static UserRelationship Find(MainDbContext db, uint userId, uint otherId)
		{
			return db.UserRelationships
				.FirstOrDefault(x => x.User1Id == userId && x.User2Id == otherId ||
									 x.User1Id == otherId && x.User2Id == userId);
		}

		public static bool Accept(MainDbContext db, uint userId, uint otherId)
		{
			var relationship = Find(db, userId, otherId);

			// may be already accepted on the site while the game still asks
			if (relationship?.ByRelationShip == Friends)
				return true;

			if (relationship?.ByRelationShip != Request || relationship.User2Id != userId)
				return false;

			relationship.ByRelationShip = Friends;
			db.SaveChanges();

			Notify(userId, otherId, 1);
			Notify(otherId, userId, 1);
			return true;
		}

		public static void Decline(MainDbContext db, uint userId, uint otherId)
		{
			var relationship = Find(db, userId, otherId);

			if (relationship?.ByRelationShip == Request && relationship.User2Id == userId)
				Remove(db, relationship, userId, otherId);
		}

		public static void Remove(MainDbContext db, UserRelationship relationship, uint userId, uint otherId)
		{
			db.UserRelationships.Remove(relationship);
			db.SaveChanges();

			Notify(otherId, userId, 3);
		}

		// what: 1 - accepted, 2 - new request, 3 - declined or removed
		public static void Notify(uint toUserId, uint fromUserId, uint what, string message = "")
		{
			NotificationQueue.AddNotification(new NotificationEvent(NotificationEventsType.FriendEvent, 0)
			{
				m_pidSource = fromUserId,
				m_uiParam1 = fromUserId,
				m_uiParam2 = what,
				m_strParam = message
			}, toUserId);
		}
	}
}
