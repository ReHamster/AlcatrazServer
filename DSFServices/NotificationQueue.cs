using DSFServices.DDL.Models;
using QNetZ;
using QNetZ.DDL;
using System.Collections.Concurrent;

namespace DSFServices
{
	public static class NotificationQueue
	{
		private static readonly ConcurrentQueue<(uint pid, NotificationEvent data)> queued = new();

		// Can be called from any thread, the server sends it if the player is online
		public static void AddNotification(NotificationEvent eventData, uint pid)
		{
			queued.Enqueue((pid, eventData));
		}

		public static void Update(QPacketHandlerPRUDP handler)
		{
			while (queued.TryDequeue(out var n))
			{
				var client = handler.GetQClientByClientPID(n.pid);

				if (client != null)
					SendNotification(handler, client, n.data);
			}
		}

		public static void SendNotification(QPacketHandlerPRUDP handler, QClient client, NotificationEvent eventData)
		{
			RMC.SendRMCCall(handler, client, RMCProtocolId.NotificationEventManager, 1, new RMCPRequestDDL<NotificationEvent>(eventData));
		}
	}
}
