package local.streamflow.discovery

import expo.modules.kotlin.modules.Module
import expo.modules.kotlin.modules.ModuleDefinition
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetSocketAddress
import java.util.concurrent.ConcurrentHashMap

class StreamFlowDiscoveryModule : Module() {
  private val servers = ConcurrentHashMap<String, Pair<String, Long>>()
  @Volatile private var socket: DatagramSocket? = null

  @Synchronized private fun start() {
    if (socket != null) return
    val listener = DatagramSocket(null)
    try {
      listener.reuseAddress = true
      listener.broadcast = true
      listener.bind(InetSocketAddress(3002))
    } catch (e: Exception) {
      listener.close()
      throw e
    }
    socket = listener
    Thread({
      val buffer = ByteArray(512)
      try {
        while (!listener.isClosed) {
          val packet = DatagramPacket(buffer, buffer.size)
          listener.receive(packet)
          val parts = String(packet.data, packet.offset, packet.length, Charsets.UTF_8).split("|")
          if (parts.size == 3 && parts[0] == "STREAM_FLOW" && parts[1] == "3001" && parts[2].isNotBlank()) {
            val address = "${packet.address.hostAddress}:3001"
            servers[address] = Pair(parts[2], System.currentTimeMillis())
          }
        }
      } catch (_: java.io.IOException) {
        // Closing the socket stops the listener.
      } finally {
        synchronized(this) { if (socket === listener) socket = null }
        listener.close()
      }
    }, "StreamFlowDiscovery").apply { isDaemon = true; start() }
  }

  @Synchronized private fun stop() {
    socket?.close()
    socket = null
    servers.clear()
  }

  override fun definition() = ModuleDefinition {
    Name("StreamFlowDiscovery")
    Function("start") { start() }
    Function("stop") { stop() }
    Function("getServers") {
      val now = System.currentTimeMillis()
      servers.entries.filter { now - it.value.second < 8000 }
        .map { mapOf("address" to it.key, "name" to it.value.first) }
        .sortedBy { it["name"] }
    }
    OnDestroy { stop() }
  }
}
