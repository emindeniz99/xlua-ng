// The phone test's thermal state and Low Power Mode (PhoneTest.cs).
#import <Foundation/Foundation.h>

extern "C" int xluaPhoneThermal(void)
{
    return (int)NSProcessInfo.processInfo.thermalState;
}

extern "C" int xluaPhoneLowPower(void)
{
    return NSProcessInfo.processInfo.lowPowerModeEnabled ? 1 : 0;
}
