using Microsoft.UI.Xaml;
using System;
using System.Linq;
using System.Net.Sockets; // <-- Added for UdpClient
using CoreOSC;
using CoreOSC.IO;         // <-- Added for CoreOSC Extension Methods
using Melanchall.DryWetMidi.Multimedia;
using Melanchall.DryWetMidi.Core;

namespace MidiToOsc
{
    public sealed partial class MainWindow : Window
    {
        // Hardware and Network Resources
        private InputDevice _midiDevice;
        private UdpClient _oscSender; // <-- Changed to UdpClient

        // Configuration
        private readonly string _midiPort = "AbletonToPro";
        private readonly string _targetIp = "192.168.1.50";
        private readonly int _targetPort = 8000;
        private readonly string _oscAddress = "/pb/1/flash";

        public MainWindow()
        {
            this.InitializeComponent();

            // Ensure we clean up hardware ports when closing the app
            this.Closed += MainWindow_Closed;

            // Initialize the OSC Sender via UdpClient
            _oscSender = new UdpClient(_targetIp, _targetPort); // <-- Changed
            LogTraffic($"OSC Sender initialized targeting {_targetIp}:{_targetPort}");

            PopulateMidiPorts();
        }

        private void PopulateMidiPorts()
        {
            var devices = InputDevice.GetAll();
            foreach (var device in devices)
            {
                MidiInputDropdown.Items.Add(device.Name);
            }

            // Auto-select "AbletonToPro" if it exists, otherwise select the first one
            var defaultPort = devices.FirstOrDefault(d => d.Name.Contains(_midiPort));
            if (defaultPort != null)
            {
                MidiInputDropdown.SelectedItem = defaultPort.Name;
            }
            else if (MidiInputDropdown.Items.Count > 0)
            {
                MidiInputDropdown.SelectedIndex = 0;
            }
        }

        private void ConnectButton_Click(object sender, RoutedEventArgs e)
        {
            if (MidiInputDropdown.SelectedItem == null) return;

            string selectedPortName = MidiInputDropdown.SelectedItem.ToString();

            try
            {
                // If we are already connected to a device, close it first
                _midiDevice?.Dispose();

                // Connect to the selected MIDI port
                _midiDevice = InputDevice.GetByName(selectedPortName);

                // Wire up the event listener
                _midiDevice.EventReceived += OnMidiEventReceived;
                _midiDevice.StartEventsListening();

                LogTraffic($"✅ Connected to MIDI Input: {selectedPortName}");
                ConnectButton.Content = "Listening...";
                ConnectButton.IsEnabled = false; // Prevent double-clicking
                MidiInputDropdown.IsEnabled = false;
            }
            catch (Exception ex)
            {
                LogTraffic($"❌ Error connecting to MIDI: {ex.Message}");
            }
        }

        // This method fires on a BACKGROUND thread every time a MIDI note arrives
        private void OnMidiEventReceived(object sender, MidiEventReceivedEventArgs e)
        {
            var midiEvent = e.Event;

            // Handle Note ON
            if (midiEvent is NoteOnEvent noteOn)
            {
                if (noteOn.Velocity > 0)
                {
                    FireOscMessage(1);
                    LogTraffic($"[Note ON]  Key: {noteOn.NoteNumber}, Vel: {noteOn.Velocity} -> Sent OSC 1");
                }
                else // Some devices send NoteOn with 0 velocity instead of NoteOff
                {
                    FireOscMessage(0);
                    LogTraffic($"[Note OFF] Key: {noteOn.NoteNumber}, Vel: 0 -> Sent OSC 0");
                }
            }
            // Handle Note OFF
            else if (midiEvent is NoteOffEvent noteOff)
            {
                FireOscMessage(0);
                LogTraffic($"[Note OFF] Key: {noteOff.NoteNumber}, Vel: {noteOff.Velocity} -> Sent OSC 0");
            }
        }

        private void FireOscMessage(int state)
        {
            try
            {
                // Create the OSC message with the integer argument (1 or 0)
                var message = new OscMessage(new Address(_oscAddress), new object[] { state });

                // Fire and forget the async send method
                _ = _oscSender.SendMessageAsync(message); // <-- Changed to extension method
            }
            catch (Exception ex)
            {
                LogTraffic($"OSC Send Error: {ex.Message}");
            }
        }

        // Safely pushes log text from background threads back to the UI thread
        private void LogTraffic(string message)
        {
            string timeStampedMessage = $"{DateTime.Now:HH:mm:ss.fff} - {message}";

            this.DispatcherQueue.TryEnqueue(() =>
            {
                TrafficLogList.Items.Add(timeStampedMessage);

                // Keep the UI fast by capping the log at 100 items
                if (TrafficLogList.Items.Count > 100)
                {
                    TrafficLogList.Items.RemoveAt(0);
                }

                // Auto-scroll to the bottom
                LogScroller.ChangeView(null, LogScroller.ExtentHeight, null);
            });
        }

        // Cleanup resources when the user closes the window
        private void MainWindow_Closed(object sender, WindowEventArgs args)
        {
            if (_midiDevice != null)
            {
                _midiDevice.StopEventsListening();
                _midiDevice.Dispose();
            }

            _oscSender?.Dispose(); // Use Dispose() for the UdpClient
        }
    }
}