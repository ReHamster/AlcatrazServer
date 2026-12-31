using DSFServices.DDL.Models;
using QNetZ;
using QNetZ.DDL;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace DSFServices
{
	public static class GameSessions
	{
		public static readonly List<GameSessionData> SessionList = new List<GameSessionData>();

		// removes player from this session only, deletes the session when it becomes empty
		public static void RemovePlayerFromSession(GameSessionData session, uint principalId)
		{
			if (!session.PublicParticipants.Remove(principalId) & !session.Participants.Remove(principalId))
				return;

			session.UpdateFilledSlots();

			// port matters: players behind the same router have the same address
			var player = NetworkPlayers.GetPlayerInfoByPID(principalId);
			if (player != null)
				session.HostURLs.RemoveAll(x => x.Compare(player.Url, ["port"]));

			if (session.TotalParticipantCount == 0)
			{
				QLog.WriteLine(1, $"Auto-deleted session {session.Id}");
				SessionList.Remove(session);
			}
		}

		// removes player from all sessions (except new one) and adds him to new one
		public static void UpdateSessionParticipation(PlayerInfo playerInfo, GameSessionKey newSessionKey, bool privateSlot)
		{
			var newSession = newSessionKey != null ? SessionList.FirstOrDefault(x => x.IsMatchingKey(newSessionKey)) : null;

			foreach (var session in SessionList.Where(x => x != newSession).ToArray())
				RemovePlayerFromSession(session, playerInfo.PID);

			if (newSession != null)
			{
				// the slot type can change
				newSession.Participants.Remove(playerInfo.PID);
				newSession.PublicParticipants.Remove(playerInfo.PID);
				(privateSlot ? newSession.Participants : newSession.PublicParticipants).Add(playerInfo.PID);
				newSession.UpdateFilledSlots();
			}

			// a session is empty until its host joins, delete those he never joined
			SessionList.RemoveAll(x => x.TotalParticipantCount == 0 && x.HostPID == playerInfo.PID);

			playerInfo.GameData().CurrentSession = newSessionKey;
		}
	}

	public class GameSessionData
	{
		public GameSessionData()
		{
			Attributes = new Dictionary<uint, uint>();
			HostURLs = new List<StationURL>();
			Participants = new HashSet<uint>();
			PublicParticipants = new HashSet<uint>();
		}

		public bool IsMatchingKey(GameSessionKey other)
		{
			return Id.Equals(other.m_sessionID) && TypeID.Equals(other.m_typeID);
		}

		public uint Id { get; set; }
		public uint TypeID { get; set; }

		public Dictionary<uint, uint> Attributes { get; set; }
		public uint HostPID { get; set; }
		public List<StationURL> HostURLs { get; set; }
		public HashSet<uint> Participants { get; set; }			// ID, Private
		public HashSet<uint> PublicParticipants { get; set; }   // ID, Public

		public void UpdateFilledSlots()
		{
			Attributes[(uint)GameSessionAttributeType.FilledPublicSlots] = (uint)PublicParticipants.Count;
			Attributes[(uint)GameSessionAttributeType.FilledPrivateSlots] = (uint)Participants.Count;
		}

		// Game with changed Lua scripts, see GameSessionAttributeType.GameVersion
		public static bool IsModifiedVersion(uint gameVersion) => gameVersion > int.MaxValue;
		public bool IsModified => IsModifiedVersion(Attributes.GetValueOrDefault((uint)GameSessionAttributeType.GameVersion));

		public int TotalParticipantCount { get => Participants.Count + PublicParticipants.Count; }
		public uint[] AllParticipants { get => Participants.Concat(PublicParticipants).ToArray(); }
	}
}
