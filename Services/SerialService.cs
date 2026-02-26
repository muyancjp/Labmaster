using System.IO.Ports;
using Labmaster.Models;

namespace Labmaster.Services;

public class SerialService : IDisposable
{
    private SerialPort? _serialPort;
    private readonly object _lock = new();
    private byte[] _buffer = new byte[4096];
    private int _bufferLength = 0;

    public event Action<RuntimeData>? DataReceived;

    public bool IsOpen => _serialPort?.IsOpen ?? false;

    public string[] GetAvailablePorts()
    {
        return SerialPort.GetPortNames();
    }

    public void Open(string portName, int baudRate = 9600)
    {
        Close();

        _serialPort = new SerialPort(portName, baudRate)
        {
            DataBits = 8,
            Parity = Parity.None,
            StopBits = StopBits.One,
            ReadTimeout = 1000,
            WriteTimeout = 1000
        };

        _serialPort.DataReceived += OnDataReceived;
        _serialPort.Open();
    }

    public void Close()
    {
        if (_serialPort != null)
        {
            _serialPort.DataReceived -= OnDataReceived;
            if (_serialPort.IsOpen)
            {
                _serialPort.Close();
            }
            _serialPort.Dispose();
            _serialPort = null;
        }
    }

    private void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        try
        {
            int bytesToRead = _serialPort!.BytesToRead;
            if (bytesToRead == 0) return;

            byte[] readBuffer = new byte[bytesToRead];
            _serialPort.Read(readBuffer, 0, bytesToRead);

            lock (_lock)
            {
                if (_bufferLength + bytesToRead > _buffer.Length)
                {
                    Array.Resize(ref _buffer, _buffer.Length + bytesToRead);
                }
                Array.Copy(readBuffer, 0, _buffer, _bufferLength, bytesToRead);
                _bufferLength += bytesToRead;
            }

            ProcessBuffer();
        }
        catch (Exception)
        {
        }
    }

    private void ProcessBuffer()
    {
        lock (_lock)
        {
            while (_bufferLength >= 16)
            {
                int startIndex = FindFrameHeader();
                if (startIndex < 0) break;

                if (_bufferLength < startIndex + 16) break;

                var data = ParseFrame(startIndex);
                if (data != null)
                {
                    DataReceived?.Invoke(data);
                }

                int consumed = startIndex + 16;
                if (consumed < _bufferLength)
                {
                    Array.Copy(_buffer, consumed, _buffer, 0, _bufferLength - consumed);
                }
                _bufferLength -= consumed;
            }
        }
    }

    private int FindFrameHeader()
    {
        for (int i = 0; i <= _bufferLength - 2; i++)
        {
            if (_buffer[i] == 0xAA && _buffer[i + 1] == 0x55)
            {
                return i;
            }
        }
        return -1;
    }

    private RuntimeData? ParseFrame(int startIndex)
    {
        byte header1 = _buffer[startIndex];
        byte header2 = _buffer[startIndex + 1];
        if (header1 != 0xAA || header2 != 0x55) return null;

        ushort realTemp = (ushort)((_buffer[startIndex + 3] << 8) | _buffer[startIndex + 2]);
        ushort targetTemp = (ushort)((_buffer[startIndex + 5] << 8) | _buffer[startIndex + 4]);
        ushort power = (ushort)((_buffer[startIndex + 7] << 8) | _buffer[startIndex + 6]);
        byte checksum = _buffer[startIndex + 8];

        byte calculatedChecksum = 0;
        for (int i = startIndex; i < startIndex + 8; i++)
        {
            calculatedChecksum ^= _buffer[i];
        }

        if (checksum != calculatedChecksum) return null;

        return new RuntimeData
        {
            RealTemperature = realTemp / 10.0,
            TargetTemperature = targetTemp / 10.0,
            Power = power / 10.0,
            Timestamp = DateTime.Now
        };
    }

    public void Dispose()
    {
        Close();
    }
}
