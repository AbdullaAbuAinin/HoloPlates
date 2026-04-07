# HoloPlates

HoloPlates is an augmented reality prototype for the visualization of **multilayer networks (MLN)**.  
The project explores how network layers can be represented, arranged, and interacted with as spatial entities in augumented reality, supporting tasks such as exploration, comparison, and focused analysis.

## Repository Structure

### [HoloPlates-Unity/](./HoloPlates-Unity)
**Unity-based augmented reality application for interactive multilayer network visualization.**  
Contains the main AR client implemented in Unity. It is responsible for rendering multilayer network structures in immersive space, managing user interaction, and supporting different visualization states such as individual layer inspection, comparison, and merged views. It also includes the Unity scene, assets, and scripts required for interaction, layout control, and AR-based visualization behavior.

### [HoloPlates-Core/](./HoloPlates-Core)
**Data preprocessing and communication pipeline for network visualization and tracking data.**  
Contains the scripts and resources used to prepare multilayer network datasets and support communication between external processes and the Unity application. It includes data files, preprocessing utilities, and networking scripts for streaming pose, marker, and image data, enabling the AR front end to load, update, and synchronize multilayer structures during runtime.

### [RemotingApp/](./RemotingApp)
**HoloLens remoting and camera-streaming support application.**  
Contains the remoting application used to connect the HoloLens device with the rest of the visualization pipeline. It includes the components needed for camera streaming, remote execution, and communication between device-side sensing and desktop-side processing, supporting marker detection, spatial alignment, and synchronization with the AR visualization.


## How to run

![image](embedded/arch.png)

1. Build and run [RemotingApp/](./RemotingApp)
2. run server.cjs and clientUdp.py
3. run Unity scene