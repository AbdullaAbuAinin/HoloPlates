const WebSocket = require('ws');
const wss = new WebSocket.Server({ port: 8080 });

let unityClient = null;

wss.on('connection', (ws) => {
  console.log('New client connected');

  ws.on('message', (message, isBinary) => {
    // 1) If it's binary, it's probably your JPEG frame: just forward it
    if (isBinary) {
      if (unityClient && unityClient.readyState === WebSocket.OPEN && unityClient !== ws) {
        unityClient.send(message, { binary: true });
      }
      return;
    }

    // 2) Text messages: parse/route
    const text = message.toString();

    // Mark Unity explicitly (only when it sends that exact hello)
    if (text === 'Im Unity') {
      unityClient = ws;
      console.log('Marked this connection as Unity client.');
      return;
    }

    // Forward pose/json/etc to Unity
    if (unityClient && unityClient.readyState === WebSocket.OPEN && unityClient !== ws) {
      unityClient.send(text); // text frame
    }

    // (Optional) remove echo; it can break your Unity JSON parsing
    // ws.send(`Echo: ${text}`);
  });

  ws.on('close', () => {
    console.log('Client disconnected');
    if (ws === unityClient) unityClient = null;
  });
});
