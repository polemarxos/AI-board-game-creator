// 3 local MQTT-over-WebSocket brokers on 8881..8883 (stand-ins for hivemq/emqx/mosquitto)
const { createServer } = require('aedes-server-factory');
const Aedes = require('aedes');
for (const port of [8881, 8882, 8883]) {
  const a = Aedes();
  createServer(a, { ws: true }).listen(port, () => console.log('broker', port));
}
