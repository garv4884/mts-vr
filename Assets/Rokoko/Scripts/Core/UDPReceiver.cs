using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

namespace Rokoko.Core
{
    public class UDPReceiver
    {
        public int sendPortNumber = 14043;
        public int receivePortNumber = 14043;
        public int bufferSize = 65000;

        private UdpClient client;
        private Thread thread;

        private bool loggedPortInUse;

        /// <summary>True when the socket is bound (Initialize succeeded and it was not stopped since). [MTS-VR]</summary>
        public bool IsBound => client != null;

        public virtual void Initialize()
        {
            if (client != null) return; // already bound [MTS-VR]
            try
            {
                client = new UdpClient(receivePortNumber);
                client.Client.ReceiveBufferSize = bufferSize * 4;
                client.Client.SendBufferSize = bufferSize;
                if (loggedPortInUse) Debug.Log($"UDPReceiver - port {receivePortNumber} bound.");
                loggedPortInUse = false;
            }
            catch (SocketException)
            {
                client = null;
                // Logged once; the owner retries (the other app may still be closing). [MTS-VR]
                if (!loggedPortInUse)
                    Debug.LogWarning($"Seem like port:{receivePortNumber} is already in use. Is plugin running already in other application? Retrying.");
                loggedPortInUse = true;
            }
            catch(System.Exception)
            {
                throw;
            }
        }

        public virtual void StartListening()
        {
            if (client == null)
            {
                Debug.LogError("UDPReceiver - Client isn't initialized.");
                return;
            }

            if (thread != null)
            {
                Debug.LogWarning("UDPReceiver - Cannot start listening. Thread is already listening");
                return;
            }

            StartListeningThread();
        }

        public virtual void StopListening()
        {
            var c = client;
            client = null; // ends the listening loop; Initialize can bind again [MTS-VR]
            try
            {
                c?.Close();
            }
            catch { }

            try
            {
                if (thread != null && thread.IsAlive)
                {
                    thread.Join(500);
                }
            }
            catch { }
            thread = null;
        }

        public virtual void Dispose()
        {
            StopListening();
            try
            {
                client?.Dispose();
            }
            catch { }
            client = null;
        }

        public void Send(string ipAddress, byte[] data)
        {
            Send(ipAddress, data, sendPortNumber);
        }

        public void Send(string ipAddress, byte[] data, int portNumber)
        {
            client?.Send(data, data.Length, new IPEndPoint(IPAddress.Parse(ipAddress), portNumber));
        }

        public void Send(IPEndPoint endPoint, byte[] data)
        {
            client?.Send(data, data.Length, endPoint);
        }

        public bool IsListening() => thread != null;

        protected virtual void OnDataReceived(byte[] data, IPEndPoint endPoint) { }

        private void StartListeningThread()
        {
            thread = new Thread(ListenToUDP);
            thread.IsBackground = true;
            thread.Start();
        }

        private void ListenToUDP()
        {
            var c = client; // this thread's socket: a later re-bind gets its own thread [MTS-VR]
            while (c != null && client == c)
            {
                try
                {
                    IPEndPoint endpoint = new IPEndPoint(IPAddress.Any, receivePortNumber);
                    byte[] data = c.Receive(ref endpoint);

                    // Fast-drain socket buffer to keep only the newest packet and eliminate cumulative delay:
                    while (client == c && c.Available > 0)
                    {
                        data = c.Receive(ref endpoint);
                    }

                    OnDataReceived(data, endpoint);
                }
                catch (ThreadAbortException) { break; }
                catch (SocketException) { }
                catch (System.ObjectDisposedException) { break; }
                catch (System.Exception ex)
                {
                    if (client != c) break;
                    Debug.Log(ex.Message);
                }
            }
        }
    }
}
