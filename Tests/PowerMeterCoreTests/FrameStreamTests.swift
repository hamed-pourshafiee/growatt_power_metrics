import Testing
@testable import PowerMeterCore

@Suite("CRC-16/MODBUS")
struct CRC16Tests {
    @Test func matchesTheStandardCheckValue() {
        #expect(CRC16.modbus(Array("123456789".utf8)) == 0x4B37)
    }

    @Test(arguments: [Fixtures.statusFrame, Fixtures.flagsFrame, Fixtures.batteryFrame, Fixtures.powerFrame])
    func verifiesFramesRecordedFromTheDevice(frame: [UInt8]) {
        let expected = UInt16(frame[frame.count - 2]) | UInt16(frame[frame.count - 1]) << 8
        #expect(CRC16.modbus(frame.dropLast(2)) == expected)
    }

    @Test func aSingleFlippedBitChangesTheChecksum() {
        let body = Array(Fixtures.batteryFrame.dropLast(2))
        let original = CRC16.modbus(body)
        for index in [0, 7, 30, body.count - 1] {
            var corrupted = body
            corrupted[index] ^= 0x01
            #expect(CRC16.modbus(corrupted) != original, "bit flip at \(index) went unnoticed")
        }
    }
}

@Suite("FrameStream")
struct FrameStreamTests {
    @Test func parsesAValidFrame() {
        var stream = FrameStream()
        let frames = stream.append(Fixtures.statusFrame)
        #expect(frames == [Frame(type: 0x50, payload: [0x00, 0x00, 0x00, 0x2A])])
        #expect(stream.rejectedFrames == 0)
    }

    @Test func rejectsABadChecksum() {
        var stream = FrameStream()
        var corrupted = Fixtures.statusFrame
        corrupted[corrupted.count - 1] ^= 0xFF
        #expect(stream.append(corrupted).isEmpty)
        #expect(stream.rejectedFrames == 1)
    }

    @Test func rejectsTheWrongMagic() {
        var stream = FrameStream()
        var corrupted = Fixtures.statusFrame
        corrupted[1] = UInt8(ascii: "X")
        #expect(stream.append(corrupted).isEmpty)
        #expect(stream.skippedBytes > 0)
    }

    @Test func waitsForTheRestOfATruncatedFrame() {
        var stream = FrameStream()
        #expect(stream.append(Fixtures.batteryFrame.prefix(10)).isEmpty)
        #expect(stream.append(Fixtures.batteryFrame.dropFirst(10)).count == 1)
        #expect(stream.rejectedFrames == 0)
    }

    @Test func waitsWhenOnlyTheHeaderHasArrived() {
        var stream = FrameStream()
        #expect(stream.append(Fixtures.powerFrame.prefix(FrameStream.headerLength)).isEmpty)
        #expect(stream.rejectedFrames == 0)
        #expect(stream.append(Fixtures.powerFrame.dropFirst(FrameStream.headerLength)).count == 1)
    }

    @Test func parsesTwoFramesFromOneChunk() {
        var stream = FrameStream()
        let frames = stream.append(Fixtures.statusFrame + Fixtures.flagsFrame)
        #expect(frames.map(\.type) == [0x50, 0x52])
    }

    @Test func joinsAFrameSplitAcrossTwoChunks() {
        var stream = FrameStream()
        #expect(stream.append(Fixtures.powerFrame.prefix(40)).isEmpty)
        let frames = stream.append(Fixtures.powerFrame.dropFirst(40))
        #expect(frames.map(\.type) == [0x51])
        #expect(frames.first?.payload.count == 73)
    }

    @Test func skipsGarbageBeforeTheMagic() {
        var stream = FrameStream()
        let frames = stream.append([0x00, UInt8(ascii: "W"), 0x13] + Fixtures.statusFrame)
        #expect(frames.map(\.type) == [0x50])
        #expect(stream.skippedBytes == 3)
    }

    @Test func resyncsAfterAnImpossibleLength() {
        var stream = FrameStream()
        let fakeHeader: [UInt8] = [0x57, 0x4C, 0x00, 0x10, 0x51, 0xFF, 0xFF]
        let frames = stream.append(fakeHeader + Fixtures.statusFrame)
        #expect(frames.map(\.type) == [0x50])
        #expect(stream.rejectedFrames == 1)
    }
}

@Suite("TLV")
struct TLVTests {
    @Test func parsesThePowerFrameBlocks() throws {
        let payload = Array(Fixtures.powerFrame[FrameStream.headerLength..<(Fixtures.powerFrame.count - 2)])
        let blocks = try #require(TLV.parse(payload))
        #expect(blocks.mapValues(\.count) == [0xAA: 24, 0xAB: 26, 0xAC: 10, 0xBA: 5])
    }

    @Test func rejectsABlockThatOverrunsThePayload() {
        #expect(TLV.parse([0xAA, 0x05, 0x01, 0x02]) == nil)
    }

    @Test func rejectsADanglingTag() {
        #expect(TLV.parse([0xAA, 0x01, 0x07, 0xAB]) == nil)
    }

    @Test func parsesAnEmptyPayload() {
        #expect(TLV.parse([]) == [:])
    }
}
