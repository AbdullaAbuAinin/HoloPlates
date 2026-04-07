import socket
from urllib.parse import quote
import cv2
import cv2.aruco as aruco
import numpy as np
from websocket import create_connection, ABNF
import math
import json
import struct

ws = create_connection("ws://localhost:8080")

streaming = False

distCoeffs = np.array([[-0.002602964,
                        -0.008751171,
                        -0.002239826,
                        -5.941804e-05,
                        0.0]], dtype=np.float32)


# hololens values
cameraMatrix = np.array([
    [682.959473,    0.0,                443.646881],
    [0.0,                 683.238281,  236.228073],
    [0.0,                    0.0,                1.0]
], dtype=np.float32)

aruco_dict = cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_4X4_50)
parameters = cv2.aruco.DetectorParameters()

markerLength = 0.05  # 5 cm
def rotationMatrixToEulerAngles(R):
    """
    Converts a 3x3 rotation matrix to Euler angles (yaw, pitch, roll) in radians.
    The result is returned in degrees.
    """
    sy = math.sqrt(R[0, 0] * R[0, 0] +  R[1, 0] * R[1, 0])
    singular = sy < 1e-6

    if not singular:
        x = math.atan2(R[2,1], R[2,2])  # roll
        y = math.atan2(-R[2,0], sy)     # pitch
        z = math.atan2(R[1,0], R[0,0])  # yaw
    else:
        x = math.atan2(-R[1,2], R[1,1])
        y = math.atan2(-R[2,0], sy)
        z = 0

    return np.degrees([z, y, x])  # yaw, pitch, roll


def my_estimatePoseSingleMarkers(corners, marker_size, mtx, distortion):
    '''
    This will estimate the rvec and tvec for each of the marker corners detected by:
       corners, ids, rejectedImgPoints = detector.detectMarkers(image)
    corners - is an array of detected corners for each detected marker in the image
    marker_size - is the size of the detected markers
    mtx - is the camera matrix
    distortion - is the camera distortion matrix
    RETURN list of rvecs, tvecs, and trash (so that it corresponds to the old estimatePoseSingleMarkers())
    '''
    marker_points = np.array([[-marker_size / 2, marker_size / 2, 0],
                              [marker_size / 2, marker_size / 2, 0],
                              [marker_size / 2, -marker_size / 2, 0],
                              [-marker_size / 2, -marker_size / 2, 0]], dtype=np.float32)
    trash = []
    rvecs = []
    tvecs = []
    for c in corners:
        nada, R, t = cv2.solvePnP(marker_points, c, mtx, distortion, False, cv2.SOLVEPNP_IPPE_SQUARE)
        rvecs.append(R)
        tvecs.append(t)
        trash.append(nada)
    return rvecs, tvecs, trash


SERVER_IP = "0.0.0.0"
SERVER_PORT = 50000

sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
sock.bind((SERVER_IP, SERVER_PORT))

print(f"[*] UDP listening on {SERVER_IP}:{SERVER_PORT}")

MAX_Z_DISTANCE = 2.0  # meters
try:
    while True:
        data, address = sock.recvfrom(200000)

        jpeg_Bytes = data[0:4]
        jpeg_size = int.from_bytes(jpeg_Bytes)

        jpeg_start = 4
        jpeg_end   = jpeg_start + jpeg_size

        jpeg_bytes = data[jpeg_start:jpeg_end]
        # 3) 16 floats = 4x4 matrix
        matrix_bytes = data[jpeg_end:jpeg_end + 16 * 8]
        matrix_flat = struct.unpack(">16d", matrix_bytes)

        # ---- rest = JPEG ----
        jpeg_array = np.frombuffer(jpeg_bytes, dtype=np.uint8)
        frame = cv2.imdecode(jpeg_array, cv2.IMREAD_COLOR)

        if frame is None:
            print("Could not decode frame (not valid image data?)")
            continue

        cv2.imshow("UDP Frame", frame)

        key = cv2.waitKey(1) & 0xFF
        # if key == ord('c'):
        gray = cv2.cvtColor(frame, cv2.COLOR_BGR2GRAY)
        detector = cv2.aruco.ArucoDetector(aruco_dict, parameters)
        corners, ids, rejectedImgPoints = detector.detectMarkers(gray)
        h, w = frame.shape[:2]
        arucoParams = detector.getDetectorParameters
        if not ids is None:
            ids = ids.flatten()
            rvecs, tvecs, trash= my_estimatePoseSingleMarkers(corners, markerLength, cameraMatrix, distCoeffs)  
            for idx in range(len(ids)): # to minimize glitching
                #print(ids[idx])
                if ids[idx] >= 7 and ids[idx] != 10:
                    break
                z = float(tvecs[idx][2][0])  # z distance in meters
                print(z)
                if z > MAX_Z_DISTANCE:
                    print(f"Skipping marker {ids[idx]}: too far ({z:.2f} m)")
                    continue

                # print("marker id: ", ids[idx])
                # print("pos_x: ", tvecs[idx][0])
                # print("pos_y: ", tvecs[idx][1])
                # print("pos_z: ", tvecs[idx][2])
                # print("Rx:", rvecs[idx][0])
                # print("Ry:", rvecs[idx][1])
                # print("Rz:", rvecs[idx][2])

                rotation_matrix, _ = cv2.Rodrigues(rvecs[idx])
                yaw, pitch, roll = rotationMatrixToEulerAngles(rotation_matrix)
                # print("Rx:", roll)
                # print("Ry:", pitch)
                # print("Rz:", yaw)
    
                # Send data to WebSocket server
                tvec = tvecs[idx].flatten().tolist()
                #rvec = [roll, pitch, yaw]
                rvec = rvecs[idx].flatten().tolist()

                marker_id = int(ids[idx])
                data = {
                    "type": "pose",
                    "id": marker_id,
                    "tvec": tvec, # [x, y, z] in meters
                    "rvec": rvec,  # Flatten the rotation matrix
                    "cameraMatrix": matrix_flat
                }
                ws.send(json.dumps(data))

except KeyboardInterrupt:
    pass
finally:
    sock.close()
    cv2.destroyAllWindows()