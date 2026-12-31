using DSFServices.DDL.Models;
using QNetZ;
using QNetZ.DDL;
using System.Collections.Generic;
using System.Linq;

namespace DSFServices
{
	public static class PartySessions
	{
		public static List<PartySessionGathering> GatheringList = new List<PartySessionGathering>();

		/// <summary>
		/// Removes player from all gatherings (except new one) and adds him to new one
		/// </summary>
		/// <param name="playerInfo"></param>
		/// <param name="newGatheringId"></param>
		public static void UpdateGatheringParticipation(PlayerInfo playerInfo, uint newGatheringId)
		{
			// remove this participant from all gatherings
			// except new one and remove station urls associated
			var oldGatherings = GatheringList.Where(x => x.Participants.Contains(playerInfo.PID) && x.Session.m_idMyself != newGatheringId).ToArray();			
			foreach (var gathering in oldGatherings)
			{
				gathering.Urls.RemoveAll(x => x.Compare(playerInfo.Url, ["port"]));
				gathering.Participants.Remove(playerInfo.PID);
			}

			// add player to new gathering if he isn't there yet
			var newGathering = GatheringList.SingleOrDefault(x => x.Session.m_idMyself == newGatheringId);
			if(newGathering != null && !newGathering.Participants.Contains(playerInfo.PID))
				newGathering.Participants.Add(playerInfo.PID);

			// delete gatherings that became empty and those the owner never joined
			// others can be empty because their owner is about to join
			GatheringList.RemoveAll(gathering => {
				if (gathering.Participants.Count > 0 || !oldGatherings.Contains(gathering) && gathering.Session.m_pidOwner != playerInfo.PID)
					return false;

				QLog.WriteLine(1, $"Auto-deleted gathering {gathering.Session.m_idMyself}");
				return true;
			});

			playerInfo.GameData().CurrentGatheringId = newGatheringId;
		}
	}

	public class PartySessionGathering
	{
		public PartySessionGathering()
		{
			Session = new HermesPartySession();
		}

		public PartySessionGathering(HermesPartySession session)
		{
			Session = session;
			Urls = new List<StationURL>();
			Participants = new HashSet<uint>();
		}

		public HermesPartySession Session { get; set; }
		public List<StationURL> Urls { get; set; } // host and player URLs
		public HashSet<uint> Participants { get; set; }
	}
}
