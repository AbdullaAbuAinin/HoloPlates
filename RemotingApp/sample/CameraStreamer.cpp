#include "pch.h"
#include "CameraStreamer.h"

#include <winrt/Windows.Media.MediaProperties.h>
#include <winrt/Windows.Storage.Streams.h>
#include <winrt/Windows.Foundation.Numerics.h>
#include <cmath>
#include <algorithm>
#include <iostream>


CameraStreamer::CameraStreamer(std::wstring const& remoteHost, uint16_t remotePort)
    : m_remoteHost(remoteHost)
    , m_remotePort(remotePort)
{
    try
    {
        namespace WS = winrt::Windows::Perception::Spatial;
        auto locator = WS::SpatialLocator::GetDefault();
        auto stationary = locator.CreateStationaryFrameOfReferenceAtCurrentLocation();
        m_referenceCS = stationary.CoordinateSystem();
    }
    catch (winrt::hresult_error const& e)
    {
        std::wcerr << L"Failed. HRESULT=0x"
            << std::hex << static_cast<uint32_t>(e.code())
            << L"\nMessage: " << e.message().c_str() << L"\n";
        return;
    }
}

void CameraStreamer::SetAttachedFrameOfReference(winrt::Windows::Perception::Spatial::SpatialLocator const& attached)
{
}


struct EulerDeg
{
    float pitchX;
    float yawY;
    float rollZ;
};

static inline float Clamp(float v, float lo, float hi)
{
    if (v < lo) return lo;
    if (v > hi) return hi;
    return v;
}

static EulerDeg MatrixToEulerYXZDeg(winrt::Windows::Foundation::Numerics::float4x4 const& m)
{
    const float r00 = m.m11, r01 = m.m12, r02 = m.m13;
    const float r10 = m.m21, r11 = m.m22, r12 = m.m23;
    const float r20 = m.m31, r21 = m.m32, r22 = m.m33;

    float pitch = std::asinf(Clamp(-r20, -1.0f, 1.0f));
    float yaw = 0.0f;
    float roll = 0.0f;

    if (std::fabs(std::cosf(pitch)) > 1e-5f)
    {
        roll = std::atan2f(r21, r22);
        yaw = std::atan2f(r10, r00);
    }
    else
    {
        roll = 0.0f;
        yaw = std::atan2f(-r01, r11);
    }

    constexpr float rad2deg = 57.29577951308232f;
    return { pitch * rad2deg, yaw * rad2deg, roll * rad2deg };
}

winrt::Windows::Foundation::IAsyncAction CameraStreamer::StartAsync()
{
    if (m_running.exchange(true))
        co_return;

    namespace WFC = winrt::Windows::Foundation;
    namespace WMC = winrt::Windows::Media::Capture;
    namespace WMCF = winrt::Windows::Media::Capture::Frames;
    namespace WMCM = winrt::Windows::Media::MediaProperties;
    namespace WN = winrt::Windows::Networking;

    // 0. Find media frame source groups (PV camera)
    auto groups = co_await WMCF::MediaFrameSourceGroup::FindAllAsync();
    if (groups.Size() == 0)
    {
        OutputDebugStringW(L"[CameraStreamer] No MediaFrameSourceGroup found (no cameras)\n");
        m_running.store(false);
        co_return;
    }

    WMCF::MediaFrameSourceGroup selectedGroup{ nullptr };
    WMCF::MediaFrameSourceInfo selectedSourceInfo{ nullptr };

    for (auto const& group : groups)
    {
        for (auto const& info : group.SourceInfos())
        {
            if (info.SourceKind() == WMCF::MediaFrameSourceKind::Color)
            {
                selectedGroup = group;
                selectedSourceInfo = info;
                break;
            }
        }
        if (selectedGroup) break;
    }

    if (!selectedGroup || !selectedSourceInfo)
    {
        OutputDebugStringW(L"[CameraStreamer] No color source found on any group\n");
        m_running.store(false);
        co_return;
    }

    // 1. Init MediaCapture with that group
    m_mediaCapture = WMC::MediaCapture{};
    WMC::MediaCaptureInitializationSettings settings{};
    settings.StreamingCaptureMode(WMC::StreamingCaptureMode::Video);
    settings.MemoryPreference(WMC::MediaCaptureMemoryPreference::Cpu);
    settings.SourceGroup(selectedGroup);

    try
    {
        co_await m_mediaCapture.InitializeAsync(settings);
    }
    catch (winrt::hresult_error const& ex)
    {
        wchar_t buf[512];
        swprintf_s(buf, L"[CameraStreamer] InitializeAsync failed: 0x%08X %s\n",
            (unsigned)ex.code().value,
            ex.message().c_str());
        OutputDebugStringW(buf);

        m_mediaCapture = nullptr;
        m_running.store(false);
        co_return;
    }

    // 2. Get the source from the group
    WMCF::MediaFrameSource selectedSource =
        m_mediaCapture.FrameSources().Lookup(selectedSourceInfo.Id());

    // 3. Choose 1280x720 if available, fall back to largest <= 1280x720
    WMCF::MediaFrameFormat desiredFormat{ nullptr };
    WMCF::MediaFrameFormat fallbackFormat{ nullptr };
    uint32_t fallbackPixels = 0;

    auto formats = selectedSource.SupportedFormats();
    for (auto const& fmt : formats)
    {
        auto videoFormat = fmt.VideoFormat();
        uint32_t w = videoFormat.Width();
        uint32_t h = videoFormat.Height();

        // Exact match preferred
        if (w == 1280 && h == 720)
        {
            desiredFormat = fmt;
            break;
        }

        // Track best fallback that is larger than old 896x504
        uint32_t pixels = w * h;
        if (pixels > fallbackPixels && pixels <= 1280u * 720u)
        {
            fallbackFormat = fmt;
            fallbackPixels = pixels;
        }
    }

    if (!desiredFormat && fallbackFormat)
        desiredFormat = fallbackFormat;

    if (desiredFormat)
    {
        try
        {
            co_await selectedSource.SetFormatAsync(desiredFormat);
            auto vf = desiredFormat.VideoFormat();
            wchar_t buf[256];
            swprintf_s(buf, L"[CameraStreamer] Using format %ux%u\n",
                vf.Width(), vf.Height());
            OutputDebugStringW(buf);
        }
        catch (winrt::hresult_error const& ex)
        {
            wchar_t buf[512];
            swprintf_s(buf, L"[CameraStreamer] SetFormatAsync failed: 0x%08X %s\n",
                (unsigned)ex.code().value,
                ex.message().c_str());
            OutputDebugStringW(buf);
        }
    }
    else
    {
        OutputDebugStringW(L"[CameraStreamer] No suitable format found; using default\n");
    }

    // 4. Create frame reader
    m_frameReader = co_await m_mediaCapture.CreateFrameReaderAsync(
        selectedSource,
        WMCM::MediaEncodingSubtypes::Bgra8()
    );

    m_frameReader.FrameArrived({ this, &CameraStreamer::OnFrameArrived });

    auto status = co_await m_frameReader.StartAsync();
    if (status != WMCF::MediaFrameReaderStartStatus::Success)
    {
        OutputDebugStringW(L"[CameraStreamer] MediaFrameReader failed to start\n");
        m_frameReader = nullptr;
        m_running.store(false);
        co_return;
    }

    // 5. UDP socket
    m_socket = winrt::Windows::Networking::Sockets::DatagramSocket{};
    WN::HostName host{ m_remoteHost };
    co_await m_socket.ConnectAsync(host, winrt::to_hstring(m_remotePort));

    OutputDebugStringW(L"[CameraStreamer] Started OK\n");
}


winrt::Windows::Foundation::IAsyncAction CameraStreamer::StopAsync()
{
    m_running.store(false);

    if (m_frameReader)
    {
        co_await m_frameReader.StopAsync();
        m_frameReader = nullptr;
    }

    m_mediaCapture = nullptr;
    m_socket = nullptr;

    co_return;
}


void CameraStreamer::OnFrameArrived(
    winrt::Windows::Media::Capture::Frames::MediaFrameReader const& sender,
    winrt::Windows::Media::Capture::Frames::MediaFrameArrivedEventArgs const&)
{
    if (!m_running.load())
        return;

    namespace WMCF = winrt::Windows::Media::Capture::Frames;
    namespace WGI = winrt::Windows::Graphics::Imaging;
    namespace WF = winrt::Windows::Foundation;
    namespace WFN = winrt::Windows::Foundation::Numerics;

    auto frame = sender.TryAcquireLatestFrame();
    if (!frame) return;

    auto vmf = frame.VideoMediaFrame();
    if (!vmf) return;

    auto coordinateSystem = frame.CoordinateSystem();
    if (!coordinateSystem) return;

    auto cameraIntrinsics = vmf.CameraIntrinsics();
    if (!cameraIntrinsics) return;

    if (!m_referenceCS) return;

    auto maybeTransform = coordinateSystem.TryGetTransformTo(m_referenceCS);
    if (!maybeTransform)
    {
        OutputDebugStringW(L"[CameraStreamer] TryGetTransformTo failed\n");
        return;
    }

    WFN::float4x4 transform = maybeTransform.Value();

    auto bitmap = vmf.SoftwareBitmap();
    if (!bitmap) return;

    WGI::SoftwareBitmap converted =
        WGI::SoftwareBitmap::Convert(
            bitmap,
            WGI::BitmapPixelFormat::Bgra8,
            WGI::BitmapAlphaMode::Ignore);

    WGI::SoftwareBitmap independentCopy = WGI::SoftwareBitmap::Copy(converted);

    SendFrameAsync(independentCopy, transform);
}


winrt::fire_and_forget CameraStreamer::SendFrameAsync(
    winrt::Windows::Graphics::Imaging::SoftwareBitmap bitmap,
    winrt::Windows::Foundation::Numerics::float4x4 transform)
{
    if (!m_socket || !bitmap) co_return;

    namespace WGI = winrt::Windows::Graphics::Imaging;
    namespace WSS = winrt::Windows::Storage::Streams;
    namespace WF = winrt::Windows::Foundation;

    try
    {
        WSS::InMemoryRandomAccessStream stream;

        // --- JPEG encoding with higher quality ---
        WGI::BitmapPropertySet propertySet;
        WGI::BitmapTypedValue qualityValue{
            winrt::box_value(0.7f),          // <<< raised from 0.4 to 0.7
            WF::PropertyType::Single
        };
        propertySet.Insert(L"ImageQuality", qualityValue);

        auto encoder = co_await WGI::BitmapEncoder::CreateAsync(
            WGI::BitmapEncoder::JpegEncoderId(),
            stream,
            propertySet
        );

        encoder.SetSoftwareBitmap(bitmap);
        co_await encoder.FlushAsync();

        // Read encoded JPEG into a buffer
        stream.Seek(0);
        WSS::DataReader reader(stream);
        uint32_t jpegSize = static_cast<uint32_t>(stream.Size());
        co_await reader.LoadAsync(jpegSize);

        // Read raw JPEG bytes into a vector
        std::vector<uint8_t> jpegData(jpegSize);
        reader.ReadBytes(jpegData);

        // --- Build full payload: [uint32 jpegSize][jpeg][16 doubles] ---
        constexpr uint32_t matrixSize = 16u * sizeof(double);  // 128 bytes
        const uint32_t totalPayloadSize = sizeof(uint32_t) + jpegSize + matrixSize;

        std::vector<uint8_t> payload(totalPayloadSize);
        uint32_t offset = 0;

        // 1) JPEG length (little-endian uint32)
        std::memcpy(payload.data() + offset, &jpegSize, sizeof(uint32_t));
        offset += sizeof(uint32_t);

        // 2) JPEG bytes
        std::memcpy(payload.data() + offset, jpegData.data(), jpegSize);
        offset += jpegSize;

        // 3) 4x4 matrix as 16 doubles, row-major
        double matValues[16] = {
            transform.m11, transform.m12, transform.m13, transform.m14,
            transform.m21, transform.m22, transform.m23, transform.m24,
            transform.m31, transform.m32, transform.m33, transform.m34,
            transform.m41, transform.m42, transform.m43, transform.m44
        };
        std::memcpy(payload.data() + offset, matValues, matrixSize);

        // --- Fragment and send via UDP ---
        //
        // Chunk header (8 bytes per packet):
        //   [uint32_t frame_id]       – ties chunks to the same frame
        //   [uint16_t chunk_index]    – 0-based index of this chunk
        //   [uint16_t total_chunks]   – how many chunks make up the frame
        //
        // Followed by up to CHUNK_DATA_SIZE bytes of payload data.

        constexpr uint32_t MAX_UDP = 65000;
        constexpr uint32_t CHUNK_HEADER = 8;                       // 4 + 2 + 2
        constexpr uint32_t CHUNK_DATA_SIZE = MAX_UDP - CHUNK_HEADER; // ~64992

        uint32_t frameId = m_frameCounter.fetch_add(1);
        uint16_t totalChunks = static_cast<uint16_t>(
            (totalPayloadSize + CHUNK_DATA_SIZE - 1) / CHUNK_DATA_SIZE);

        auto outStream = m_socket.OutputStream();

        for (uint16_t i = 0; i < totalChunks; ++i)
        {
            uint32_t dataOffset = i * CHUNK_DATA_SIZE;
            uint32_t dataLen = (std::min)(CHUNK_DATA_SIZE,
                totalPayloadSize - dataOffset);

            // Build one UDP packet: header + data
            WSS::DataWriter writer;
            writer.ByteOrder(WSS::ByteOrder::LittleEndian);

            writer.WriteUInt32(frameId);
            writer.WriteUInt16(i);
            writer.WriteUInt16(totalChunks);
            writer.WriteBytes(
                winrt::array_view<const uint8_t>(
                    payload.data() + dataOffset, dataLen));

            auto outBuffer = writer.DetachBuffer();
            co_await outStream.WriteAsync(outBuffer);
        }
    }
    catch (winrt::hresult_error const& ex)
    {
        wchar_t buf[512];
        swprintf_s(
            buf,
            L"[CameraStreamer] SendFrameAsync failed: 0x%08X %s\n",
            (unsigned)ex.code().value,
            ex.message().c_str());
        OutputDebugStringW(buf);
    }
}