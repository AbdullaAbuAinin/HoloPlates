import socket
from urllib.parse import quote
import cv2
import cv2.aruco as aruco
import numpy as np
from websocket import create_connection, ABNF
import math
import json
import struct
import time

ws = create_connection("ws://localhost:8080")

streaming = False

distCoeffs = np.array([[-0.002602964,
                        -0.008751171,
                        -0.002239826,
                        -5.941804e-05,
                        0.0]], dtype=np.float32)


cameraMatrix = np.array([
    [682.959473,  0.0,                       443.646881],
    [0.0,                      683.238281,     236.228073],
    [0.0,                      0.0,                        1.0]
], dtype=np.float32)

aruco_dict = cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_4X4_50)
parameters = cv2.aruco.DetectorParameters()

markerLength = 0.05  # 5 cm

def rotationMatrixToEulerAngles(R):
    sy = math.sqrt(R[0, 0] * R[0, 0] + R[1, 0] * R[1, 0])
    singular = sy < 1e-6

    if not singular:
        x = math.atan2(R[2, 1], R[2, 2])
        y = math.atan2(-R[2, 0], sy)
        z = math.atan2(R[1, 0], R[0, 0])
    else:
        x = math.atan2(-R[1, 2], R[1, 1])
        y = math.atan2(-R[2, 0], sy)
        z = 0

    return np.degrees([z, y, x])


def my_estimatePoseSingleMarkers(corners, marker_size, mtx, distortion):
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
sock.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 4 * 1024 * 1024)  # 4 MB receive buffer
sock.bind((SERVER_IP, SERVER_PORT))

print(f"[*] UDP listening on {SERVER_IP}:{SERVER_PORT}")

MAX_Z_DISTANCE = 1.5 # meters

POSITION_THRESHOLD = 0.005
ROTATION_THRESHOLD = 0.05
last_sent_poses = {}

CHUNK_HEADER_SIZE = 8
MAX_PENDING_FRAMES = 8          # keep at most N incomplete frames
FRAME_TIMEOUT_SEC = 1.0         # drop incomplete frames older than this

# { frame_id: { 'chunks': {idx: bytes}, 'total': int, 'ts': float } }
pending_frames = {}


def try_assemble_frame(frame_id):
    """Return assembled payload bytes if all chunks arrived, else None."""
    entry = pending_frames.get(frame_id)
    if entry is None:
        return None
    if len(entry['chunks']) < entry['total']:
        return None

    # Concatenate in order
    payload = b''.join(entry['chunks'][i] for i in range(entry['total']))
    del pending_frames[frame_id]
    return payload


def gc_pending_frames():
    """Remove stale incomplete frames."""
    now = time.monotonic()
    stale = [fid for fid, e in pending_frames.items()
             if now - e['ts'] > FRAME_TIMEOUT_SEC]
    for fid in stale:
        del pending_frames[fid]

    # Also cap the dict size (keep only newest)
    if len(pending_frames) > MAX_PENDING_FRAMES:
        sorted_ids = sorted(pending_frames.keys())
        for fid in sorted_ids[:-MAX_PENDING_FRAMES]:
            del pending_frames[fid]


def process_payload(data):
    """Process a fully reassembled payload (same format as before)."""
    jpeg_size = int.from_bytes(data[0:4], byteorder='little')

    jpeg_start = 4
    jpeg_end = jpeg_start + jpeg_size
    jpeg_bytes = data[jpeg_start:jpeg_end]

    matrix_bytes = data[jpeg_end:jpeg_end + 16 * 8]
    matrix_flat = struct.unpack("<16d", matrix_bytes)

    #print(matrix_flat)
    jpeg_array = np.frombuffer(jpeg_bytes, dtype=np.uint8)
    frame = cv2.imdecode(jpeg_array, cv2.IMREAD_COLOR)

    if frame is None:
        print("Could not decode frame (not valid image data?)")
        return

    cv2.imshow("UDP Frame", frame)
    cv2.waitKey(1)

    gray = cv2.cvtColor(frame, cv2.COLOR_BGR2GRAY)
    detector = cv2.aruco.ArucoDetector(aruco_dict, parameters)
    corners, ids, rejectedImgPoints = detector.detectMarkers(gray)

    if ids is not None:
        ids = ids.flatten()
        rvecs, tvecs, trash = my_estimatePoseSingleMarkers(
            corners, markerLength, cameraMatrix, distCoeffs)

        for idx in range(len(ids)):
            if ids[idx] >= 7 and ids[idx] != 10:
                break

            z = float(tvecs[idx][2][0])

            if z > MAX_Z_DISTANCE:
                continue

            tvec_list = tvecs[idx].flatten().tolist()
            rvec_list = rvecs[idx].flatten().tolist()
            marker_id = int(ids[idx])

            send_update = True

            if marker_id in last_sent_poses:
                last_tvec = last_sent_poses[marker_id]['tvec']
                last_rvec = last_sent_poses[marker_id]['rvec']

                pos_diff = np.linalg.norm(
                    np.array(tvec_list) - np.array(last_tvec))
                rot_diff = np.linalg.norm(
                    np.array(rvec_list) - np.array(last_rvec))

                if pos_diff < POSITION_THRESHOLD and rot_diff < ROTATION_THRESHOLD:
                    send_update = False

            if send_update:
                data_payload = {
                    "type": "pose",
                    "id": marker_id,
                    "tvec": tvec_list,
                    "rvec": rvec_list,
                    "cameraMatrix": matrix_flat
                }
                ws.send(json.dumps(data_payload))

                last_sent_poses[marker_id] = {
                    'tvec': tvec_list,
                    'rvec': rvec_list
                }
                print(f"Sent update to Unity for marker {marker_id} at Z: {z:.2f}m")


try:
    while True:
        raw, address = sock.recvfrom(70000)   # slightly above 65K max UDP

        if len(raw) < CHUNK_HEADER_SIZE:
            continue

        # Parse chunk header
        frame_id = struct.unpack_from("<I", raw, 0)[0]
        chunk_idx = struct.unpack_from("<H", raw, 4)[0]
        total_chunks = struct.unpack_from("<H", raw, 6)[0]
        chunk_data = raw[CHUNK_HEADER_SIZE:]

        # Store chunk
        if frame_id not in pending_frames:
            pending_frames[frame_id] = {
                'chunks': {},
                'total': total_chunks,
                'ts': time.monotonic()
            }

        pending_frames[frame_id]['chunks'][chunk_idx] = chunk_data

        payload = try_assemble_frame(frame_id)
        if payload is not None:
            process_payload(payload)

        # Periodic cleanup
        gc_pending_frames()

except KeyboardInterrupt:
    pass
finally:
    sock.close()
    cv2.destroyAllWindows()