import socket
import urllib.request
import json
import time
import sys
import subprocess
import os

SERVER_IP = "127.0.0.1"
TCP_PORT = 5000
UDP_PORT = 5001
HTTP_PORT = 5236

def is_server_running():
    try:
        req = urllib.request.urlopen(f"http://{SERVER_IP}:{HTTP_PORT}/api/stats", timeout=1.0)
        return req.getcode() == 200
    except Exception:
        return False

def ensure_server_running():
    if is_server_running():
        print("ChatServer is already running.")
        return None

    print("ChatServer is not running. Launching ChatServer process automatically...")
    project_dir = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    server_proj = os.path.join(project_dir, "ChatServer", "ChatServer.csproj")
    
    proc = subprocess.Popen(
        ["dotnet", "run", "--project", server_proj],
        cwd=project_dir,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL
    )

    # Wait up to 15 seconds for server to start
    for _ in range(30):
        time.sleep(0.5)
        if is_server_running():
            print("ChatServer started and ready!")
            return proc

    proc.terminate()
    raise RuntimeError("Timed out waiting for ChatServer to start.")

def test_integration():
    server_proc = ensure_server_running()
    try:
        print("\n=== STARTING INTEGRATION TESTS ===")

        # 1. Test HTTP Server Stats initially
        print("\n1. Testing HTTP GET /api/stats (initial)...")
        req = urllib.request.urlopen(f"http://{SERVER_IP}:{HTTP_PORT}/api/stats")
        res = json.loads(req.read().decode('utf-8'))
        print("   Initial stats:", res)
        assert "onlineUsers" in res
        assert "totalMessages" in res

        # 2. Connect Client A (TCP & UDP)
        print("\n2. Connecting Client A...")
        tcp_a = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        tcp_a.connect((SERVER_IP, TCP_PORT))
        
        udp_a = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        udp_a.bind(('', 0)) # dynamic port
        udp_a.sendto(b"CONNECT:ClientA", (SERVER_IP, UDP_PORT))

        time.sleep(0.5)

        # 3. Connect Client B (TCP & UDP)
        print("\n3. Connecting Client B...")
        tcp_b = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        tcp_b.connect((SERVER_IP, TCP_PORT))

        udp_b = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        udp_b.bind(('', 0))
        udp_b.sendto(b"CONNECT:ClientB", (SERVER_IP, UDP_PORT))

        time.sleep(0.5)

        # Client A should receive "ClientB ONLINE" over UDP
        udp_a.settimeout(2.0)
        try:
            data_a, _ = udp_a.recvfrom(1024)
            msg_a = data_a.decode('utf-8')
            print(f"   [UDP Notification received by Client A]: {msg_a}")
            assert msg_a == "ClientB ONLINE"
        except socket.timeout:
            print("   ERROR: Client A timed out waiting for ClientB ONLINE notification!")
            sys.exit(1)

        # 4. Test TCP Message Broadcasting
        print("\n4. Testing TCP Broadcast (Client A -> Client B)...")
        test_msg = "ClientA: Hello World!"
        tcp_a.sendall(test_msg.encode('utf-8'))

        time.sleep(0.5)

        tcp_b.settimeout(2.0)
        try:
            data_b = tcp_b.recv(1024)
            msg_b = data_b.decode('utf-8')
            print(f"   [TCP Message received by Client B]: {msg_b}")
            assert msg_b == test_msg
        except socket.timeout:
            print("   ERROR: Client B timed out waiting for TCP message!")
            sys.exit(1)

        # Ensure Client A did not receive its own TCP message back
        tcp_a.settimeout(0.5)
        try:
            extra_data = tcp_a.recv(1024)
            print("   ERROR: Client A received its own message back!", extra_data)
            sys.exit(1)
        except socket.timeout:
            print("   [TCP Check Passed]: Client A did not receive back its own message (as required).")

        # 5. Test HTTP Weather API integration
        print("\n5. Testing External Open-Meteo Weather HTTP API...")
        weather_req = urllib.request.urlopen("https://api.open-meteo.com/v1/forecast?latitude=55.75&longitude=37.61&current_weather=true")
        weather_res = json.loads(weather_req.read().decode('utf-8'))
        temp = weather_res["current_weather"]["temperature"]
        print(f"   Fetched Moscow temperature: {temp}°C")
        assert isinstance(temp, (int, float))

        # 6. Test HTTP Stats during active session
        print("\n6. Testing HTTP GET /api/stats (mid-session)...")
        req = urllib.request.urlopen(f"http://{SERVER_IP}:{HTTP_PORT}/api/stats")
        res = json.loads(req.read().decode('utf-8'))
        print("   Mid-session stats:", res)
        assert res["onlineUsers"] >= 1
        assert res["totalMessages"] >= 1

        # 7. Disconnect Client B (UDP Disconnect Notification)
        print("\n7. Disconnecting Client B...")
        udp_b.sendto(b"DISCONNECT:ClientB", (SERVER_IP, UDP_PORT))
        time.sleep(0.5)

        try:
            data_a, _ = udp_a.recvfrom(1024)
            msg_a = data_a.decode('utf-8')
            print(f"   [UDP Notification received by Client A]: {msg_a}")
            assert msg_a == "ClientB OFFLINE"
        except socket.timeout:
            print("   ERROR: Client A timed out waiting for ClientB OFFLINE notification!")
            sys.exit(1)

        # 8. Check updated user count via HTTP
        print("\n8. Testing HTTP GET /api/stats/users (after disconnect)...")
        req = urllib.request.urlopen(f"http://{SERVER_IP}:{HTTP_PORT}/api/stats/users")
        res = json.loads(req.read().decode('utf-8'))
        print("   Updated users count stats:", res)

        # Cleanup
        tcp_a.close()
        tcp_b.close()
        udp_a.close()
        udp_b.close()

        print("\n=== ALL INTEGRATION TESTS PASSED SUCCESSFULLY! ===")

    finally:
        if server_proc is not None:
            print("Stopping automatically launched ChatServer...")
            server_proc.terminate()
            server_proc.wait()

if __name__ == "__main__":
    test_integration()
