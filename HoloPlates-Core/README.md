Data preprocessing and communication pipeline for network visualization and tracking data.
This folder contains the scripts used to prepare network datasets and support runtime communication between external processes and the Unity application. It includes preprocessing resources for multilayer network data, [Harry Potter Dataset](https://github.com/nikhil-ravi/harry-potter-interactions), exported JSON files describing node and layer structures, and Python/Node.js utilities for streaming pose, marker, and image data through WebSocket and UDP connections. In practice, this folder bridges raw data, tracking input, and the AR front end, enabling the system to load multilayer structures and update them dynamically during interaction.

- Python 3.13
- Opencv-python 4.13.0.92
- Node 24.13.1


```npm install```