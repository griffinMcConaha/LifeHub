namespace LifeHub.Core.LifeOs;

/// <summary>
/// The built-in track: one embedded topic a day, in an order that builds on itself. Keys are stored
/// with your history, so never change one; reword a lesson freely. New lessons can go anywhere.
/// </summary>
public static class EmbeddedTrack
{
    public const string C = "C and memory";
    public const string Interrupts = "Interrupts and timers";
    public const string Peripherals = "Peripherals";
    public const string Buses = "Buses and radios";
    public const string Rtos = "RTOS";
    public const string Debugging = "Debugging";
    public const string Power = "Power";
    public const string Tools = "Testing and tools";
    public const string Boot = "Boot and updates";
    public const string Design = "Design";

    private static SkillLesson L(string key, string area, string title, string summary, string tryIt, params (string Front, string Back)[] cards) =>
        new(key, area, title, summary, tryIt, [.. cards.Select(c => new LessonCard(c.Front, c.Back))]);

    public static IReadOnlyList<SkillLesson> Lessons { get; } =
    [
        L("c-volatile", C, "What volatile does, and doesn't",
            "volatile makes the compiler perform every read and write as written, which you need for hardware registers and for variables an interrupt changes. It says nothing about atomicity or ordering against other cores, so it never replaces a critical section.",
            "Poll a flag that an interrupt sets, build at -O2 with and without volatile, and compare the loops in the disassembly.",
            ("What does volatile guarantee?", "Every access in the source becomes a real load or store, in order with other volatile accesses. It does not make anything atomic."),
            ("Is counter++ on a volatile variable shared with an ISR safe?", "No. It's a read, modify and write; an interrupt between the load and the store loses an update. Mask the interrupt or use an atomic.")),

        L("c-memory-map", C, "Where your variables live",
            "Code and constants sit in flash (.text, .rodata). Initialized globals live in RAM (.data) but start life in flash, and startup code copies them over. Zero-initialized globals (.bss) are cleared before main. The stack and heap take the RAM that's left.",
            "Run arm-none-eabi-size on a build, then find your biggest .data and .bss symbols in the linker map file.",
            ("Where do initialized globals live at run time, and where do their starting values come from?", "In .data in RAM. Startup code copies their starting values from flash before main."),
            ("What does startup code do with .bss?", "Fills it with zeros before main runs.")),

        L("c-fixed-width", C, "Fixed-width types and integer promotion",
            "Use the stdint types (uint8_t, int32_t) when size matters, as it does for registers and wire formats. Arithmetic on anything smaller than int is done in int after promotion, which surprises people with comparisons and shifts on small unsigned types.",
            "Predict, then print, what (uint8_t)200 + (uint8_t)100 gives, and what ~(uint8_t)0x0F compares equal to.",
            ("uint8_t a = 200, b = 100. What type is a + b computed in, and what's the result?", "int, because of integer promotion, so 300. It only wraps if you store it back in a uint8_t."),
            ("Why use uint32_t rather than unsigned long for a 32-bit register?", "unsigned long's width depends on the platform. uint32_t is exactly 32 bits everywhere.")),

        L("c-bit-manipulation", C, "Setting and clearing bits safely",
            "Set with |=, clear with &= ~, toggle with ^=, test with &. Each of those on a register is a read, modify and write that an interrupt can break in the middle. Many MCUs give you atomic alternatives, like the set and reset register on STM32 GPIO.",
            "Write SET_BIT, CLEAR_BIT and TEST_BIT macros with unsigned shifts, then drive one STM32 pin through BSRR instead of ODR.",
            ("How do you clear bit 5 of REG?", "REG &= ~(1u << 5);"),
            ("Why does STM32 GPIO have a BSRR register?", "It sets or resets pins with a single write, so there's no read, modify and write for an interrupt to break.")),

        L("c-struct-packing", C, "Alignment and padding in structs",
            "The compiler pads struct members to their natural alignment, so field order changes the size. Packing removes the padding but can produce unaligned accesses, which are slow on most cores and fault outright on Cortex-M0.",
            "Print sizeof and offsetof for a struct of uint8_t, uint32_t, uint8_t, then reorder the fields largest first and print again.",
            ("sizeof(struct { uint8_t a; uint32_t b; uint8_t c; }) on a typical 32-bit target?", "12: three bytes of padding after a and three after c. Ordering b, a, c gives 8."),
            ("What's the risk of __attribute__((packed)) on a Cortex-M0?", "Unaligned word accesses fault on M0, and the compiler may fall back to slow byte-by-byte code.")),

        L("c-const-flash", C, "const, pointers and keeping tables in flash",
            "Marking a table const lets the linker leave it in flash (.rodata) instead of copying it into scarce RAM. Where const sits in a pointer declaration decides what is read-only: the data, the pointer, or both.",
            "Make a 1 KB lookup table, build it with and without const, and compare RAM use in the size output.",
            ("const uint8_t *p versus uint8_t *const p?", "The first points at read-only data and can move. The second can't move, but the data can change."),
            ("Why mark a large lookup table const on an MCU?", "So it stays in flash (.rodata) and isn't copied into RAM at startup.")),

        L("c-undefined-behavior", C, "Undefined behavior that bites in firmware",
            "Signed overflow, shifting by the type's width or into the sign bit, and reading an object through an incompatible pointer are all undefined. Optimizers assume they never happen, so code that 'worked' at -O0 breaks at -O2.",
            "Build with -fsanitize=undefined on your PC for the parts of your firmware logic that run on a host, and see what it reports.",
            ("Is 1 << 31 safe when 1 is an int?", "No. Shifting into the sign bit of a 32-bit int is undefined. Write 1u << 31."),
            ("What's the safe way to read a float's bits as a uint32_t?", "memcpy it into a uint32_t; the compiler turns that into a plain move. A pointer cast breaks strict aliasing.")),

        L("c-stack-usage", C, "Knowing how much stack you use",
            "Stack overflows corrupt whatever sits below the stack, and they show up as random faults. GCC can report each function's frame size, and filling the stack with a pattern at boot shows how deep it really went.",
            "Build with -fstack-usage, find your deepest call chain, then paint the stack with 0xDEADBEEF at startup and check the high-water mark after a stress run.",
            ("How do you measure real stack use at run time?", "Fill the stack with a known pattern at startup, run, then see how much of the pattern was overwritten."),
            ("Which GCC flag reports each function's stack frame?", "-fstack-usage, which writes a .su file per source file.")),

        L("irq-nvic", Interrupts, "NVIC priorities and preemption",
            "On Cortex-M a lower priority number means more urgent, and a more urgent interrupt preempts a running ISR. Priority grouping splits the bits into preemption and sub-priority. The core saves registers in hardware and can tail-chain straight into the next pending ISR.",
            "Set two timer interrupts to different priorities, toggle a pin in each, and watch one interrupt the other on a logic analyzer.",
            ("On Cortex-M, is priority 1 more or less urgent than priority 5?", "More urgent. Lower numbers preempt higher numbers."),
            ("What is tail-chaining?", "Going straight from one ISR into the next pending one without restoring and saving the context in between.")),

        L("irq-isr-rules", Interrupts, "Writing a good ISR",
            "Keep ISRs short: clear the flag, grab the data, hand the rest to a task or the main loop. Never block or wait in one. Clearing the flag as the last instruction can let the interrupt fire again, because the write can still be in flight when the ISR returns.",
            "Take an ISR that does real work and move the work to the main loop or a task, leaving only a flag or queue write in the ISR.",
            ("What happens if an ISR doesn't clear the peripheral's interrupt flag?", "The interrupt fires again as soon as the ISR returns, over and over."),
            ("What's the usual pattern for long work triggered by an interrupt?", "The ISR records the event (flag, queue, notification) and a task or the main loop does the work.")),

        L("irq-critical-sections", Interrupts, "Critical sections: PRIMASK and BASEPRI",
            "Masking interrupts protects data shared with ISRs. PRIMASK masks every configurable interrupt; BASEPRI masks only those at or below a priority, so urgent ones keep running. Save and restore the old state so nested sections don't re-enable interrupts early.",
            "Write enter and exit functions that save PRIMASK, disable interrupts, and restore the saved value, then nest two calls.",
            ("PRIMASK versus BASEPRI?", "PRIMASK masks all configurable interrupts. BASEPRI masks only those at or below a priority, leaving more urgent ones running."),
            ("Why restore the saved interrupt state instead of always re-enabling?", "So a nested critical section doesn't turn interrupts back on while an outer one still needs them off.")),

        L("timer-basics", Interrupts, "Timer prescaler and auto-reload",
            "A timer counts at its clock divided by (prescaler + 1) and wraps when it reaches the auto-reload value, raising an update event. Update rate = clock / (PSC + 1) / (ARR + 1).",
            "Configure a timer for a 1 ms tick from your board's timer clock and check it against a scope.",
            ("Timer clock 84 MHz, PSC = 83, ARR = 999. What is the update rate?", "84 MHz / 84 / 1000 = 1 kHz."),
            ("What is ARR?", "The auto-reload value: the counter counts up to it, wraps, and raises an update event.")),

        L("timer-pwm", Interrupts, "PWM from a timer",
            "In PWM mode 1 the output is high while the counter is below the compare value, so duty = CCR / (ARR + 1). Center-aligned mode counts up and down, giving symmetric edges that motor drives like.",
            "Fade an LED by changing CCR in the update interrupt, then try center-aligned mode and compare the waveform.",
            ("ARR = 999 and CCR = 250 in PWM mode 1. What's the duty cycle?", "25%."),
            ("Why use center-aligned PWM for motor drives?", "Symmetric edges lower harmonics, and the middle of the period is a clean moment to sample current.")),

        L("timer-input-capture", Interrupts, "Measuring signals with input capture",
            "Input capture latches the counter on an edge, so the difference between two captures is a period or pulse width. Encoder mode counts up and down straight from quadrature A and B signals.",
            "Measure the frequency of a signal generator or another timer's PWM with input capture and print it.",
            ("How do you measure a pulse's width with a timer?", "Capture on both edges (or on two channels) and multiply the difference in counts by the tick period."),
            ("Which timer mode reads a quadrature encoder directly?", "Encoder mode: the counter goes up or down from the A and B signals.")),

        L("timer-debounce", Interrupts, "Debouncing buttons",
            "Mechanical contacts bounce for a few milliseconds. Rather than delaying inside an edge interrupt, sample the pin from a periodic tick and accept a new state only after several equal readings in a row.",
            "Sample a button every 5 ms and require 4 matching reads, then count presses and confirm one press counts once.",
            ("Why not debounce with a delay inside the button's ISR?", "It blocks everything at that priority and below. Sample from a tick and require several stable reads instead."),
            ("Roughly how long do switch contacts bounce?", "Usually under 10 ms, though cheap switches can go longer.")),

        L("dma-basics", Peripherals, "DMA and double buffering",
            "DMA moves data between peripherals and memory without the CPU. Circular mode with half and full transfer interrupts gives you a double buffer for free. On cores with a data cache, DMA and the CPU can see different copies of the same memory.",
            "Stream ADC or UART data into a circular buffer and process each half in the half and full transfer callbacks.",
            ("What does circular DMA with half-transfer interrupts let you do?", "Double-buffer: process the first half while the second fills, then swap."),
            ("What's the classic DMA bug on a Cortex-M7?", "Cache coherency: the CPU reads stale cache after DMA writes RAM. Clean or invalidate the cache, or use a non-cacheable region.")),

        L("adc-sampling", Peripherals, "Getting good ADC readings",
            "Each count is Vref / 2^bits. The sampling capacitor has to charge through the source's resistance, so a high-impedance source needs a longer sampling time or a buffer. Averaging (oversampling) trades speed for noise.",
            "Read a pot at the shortest and longest sampling times and compare the noise and offset.",
            ("12-bit ADC with a 3.3 V reference: how many volts per count?", "3.3 / 4096, about 0.81 mV."),
            ("Why lengthen the sampling time for a high-impedance source?", "The sample capacitor needs longer to charge through the source's resistance, or readings come out low.")),

        L("gpio-modes", Peripherals, "Push-pull, open-drain and pull-ups",
            "Push-pull drives high and low. Open-drain only pulls low and needs a pull-up, which lets several devices share a line safely. The speed setting changes edge rate, and faster edges mean more ringing and EMI.",
            "Drive one line from two pins in open-drain with a pull-up and show neither can damage the other.",
            ("Why is I2C open-drain?", "Any device can pull a line low without fighting one driving high, which allows clock stretching and arbitration."),
            ("What does the GPIO speed setting change?", "Edge slew rate. Use the slowest that works to cut ringing and EMI.")),

        L("watchdog", Peripherals, "Watchdogs that actually catch hangs",
            "A watchdog resets the chip if it isn't refreshed in time. Refreshing it from a timer interrupt defeats it, because the interrupt keeps running when tasks hang. A window watchdog also catches refreshes that come too early.",
            "Make each task set a check-in bit, and refresh the watchdog from one place only when every bit is set.",
            ("Where should a multitask system refresh its watchdog?", "In one place that refreshes only after every task has checked in, not in a timer ISR."),
            ("What does a window watchdog catch that a plain one doesn't?", "Refreshes that come too early, such as a runaway loop hammering the refresh.")),

        L("clock-tree", Peripherals, "Clock trees and flash wait states",
            "Most MCUs start on an internal RC oscillator and switch to a PLL fed from a crystal. Flash can't keep up at higher clocks, so wait states have to go up before the clock does. Internal oscillators drift more than crystals, which matters for UART and USB.",
            "Read your startup clock setup line by line and note the order: oscillator, PLL, wait states, switch, bus dividers.",
            ("Why must flash wait states go up before you raise the system clock?", "Flash can't be read in one cycle at the higher clock, so the CPU would fetch garbage and fault."),
            ("Crystal (HSE) or internal RC (HSI) for fast, reliable UART?", "The crystal. The internal RC drifts more with temperature, which eats into the UART's timing margin.")),

        L("uart-framing", Buses, "UART framing and baud error",
            "Each UART frame is a start bit, data bits, optional parity and stop bits. The receiver samples near the middle of each bit, so both ends' baud errors add up. A stop bit read as 0 is a framing error.",
            "Compute your MCU's actual baud from its clock and divider and work out the error against the nominal rate.",
            ("Roughly how much combined baud mismatch can 8N1 tolerate?", "Around 4 to 5% in total, so aim for about 2% or less at each end."),
            ("What causes a UART framing error?", "The stop bit read as 0: wrong baud rate, noise, or a break condition.")),

        L("spi-modes", Buses, "SPI modes and chip select",
            "CPOL sets the clock's idle level and CPHA picks which edge samples, giving modes 0 to 3; both ends must match. SPI is full duplex, so every byte sent clocks a byte in, and chip select frames each transaction.",
            "Read a sensor's ID register over SPI, then deliberately set the wrong mode and see what comes back.",
            ("What does SPI mode 0 mean?", "CPOL = 0 (clock idles low) and CPHA = 0 (data sampled on the first, rising edge)."),
            ("Why read the receive register even when you only send on SPI?", "It's full duplex: unread bytes cause overruns and stale data next time.")),

        L("i2c-basics", Buses, "I2C addressing, pull-ups and stuck buses",
            "I2C uses 7-bit addresses, an ACK after each byte and open-drain lines with pull-ups sized for the bus capacitance. A reset mid-transfer can leave a device holding SDA low, which you clear by clocking SCL by hand.",
            "Write a bus scan that tries every address, then write a recovery routine that clocks SCL nine times and sends a STOP.",
            ("How do you recover an I2C bus stuck with SDA low?", "Clock SCL by hand, up to nine times, until the device lets SDA go, then send a STOP."),
            ("What limits how large the I2C pull-ups can be?", "Bus capacitance and the rise-time limit for the speed: more capacitance means smaller resistors.")),

        L("can-basics", Buses, "CAN arbitration and error states",
            "CAN is a differential bus where a dominant 0 overrides a recessive 1, so the lowest ID wins arbitration without losing a bit. Nodes count errors and step from error active to error passive to bus-off.",
            "Sketch two nodes sending IDs 0x123 and 0x120 at once and work out bit by bit which one wins.",
            ("Which message wins CAN arbitration?", "The one with the lowest ID, because dominant 0 bits override recessive 1s."),
            ("What does bus-off mean for a CAN node?", "Its transmit error count passed 255, so it stops sending until it sees 128 runs of 11 recessive bits.")),

        L("lora-basics", Buses, "LoRa spreading factor and time on air",
            "Higher spreading factors reach further and decode weaker signals, but each step roughly doubles the time on air. Time on air drives battery use and how often you're allowed to transmit, so pick the lowest SF that still links.",
            "Use a LoRa airtime calculator to compare a 20-byte packet at SF7 and SF12 at 125 kHz, then check it against your send interval.",
            ("What does moving from SF7 to SF12 do?", "More range and sensitivity, but about 32 times the time on air, since each step roughly doubles it."),
            ("Why does time on air matter for LoRa in the US 915 MHz band?", "Battery use, and hopping rules that limit each transmission's dwell time on a channel to 400 ms.")),

        L("gps-nmea", Buses, "Reading GPS: NMEA sentences",
            "GPS modules talk in NMEA text sentences such as GGA (fix and altitude) and RMC (position, speed, date). Each ends with a checksum to verify before trusting it. Many modules also have a binary protocol, like u-blox UBX, that's more compact.",
            "Write a parser that checks the checksum and pulls latitude, longitude and fix quality from a GGA line.",
            ("How is an NMEA checksum computed?", "XOR of every character between $ and *, written as two hex digits."),
            ("In a GGA sentence, what does fix quality 0 mean?", "No fix, so the position fields can't be trusted.")),

        L("rtos-scheduling", Rtos, "How FreeRTOS picks the next task",
            "FreeRTOS runs the highest-priority task that's ready. Tasks of equal priority share the CPU each tick if time slicing is on. A busy high-priority task that never blocks starves everything below it.",
            "Create three tasks at two priorities, have one never block, and watch which tasks still run.",
            ("Which task does FreeRTOS run?", "The highest-priority ready task. Equal priorities take turns each tick if time slicing is on."),
            ("What happens if a high-priority task never blocks?", "Every lower-priority task starves: it only runs when higher ones block.")),

        L("rtos-queues", Rtos, "Queues, and calling FreeRTOS from an ISR",
            "Queues copy items by value, which makes them safe to share. Inside an ISR you must use the FromISR versions, which tell you whether a more important task woke so you can switch to it on the way out.",
            "Send ADC readings from an ISR to a task through a queue, with portYIELD_FROM_ISR at the end of the ISR.",
            ("Why do FreeRTOS ISR functions take pxHigherPriorityTaskWoken?", "To tell you a more important task was unblocked, so you call portYIELD_FROM_ISR and switch to it as the ISR exits."),
            ("Does xQueueSend copy the data or a pointer?", "It copies the item by value. Send a pointer as the item if you want to share a buffer.")),

        L("rtos-mutex-vs-semaphore", Rtos, "Mutexes versus semaphores",
            "A mutex has an owner and priority inheritance, so it guards a shared resource. A binary semaphore has neither and is for signaling, such as an ISR telling a task data is ready. Mutexes can't be used from ISRs.",
            "Guard a shared UART with a mutex across two tasks, then replace an ISR-to-task flag with a binary semaphore.",
            ("Mutex or binary semaphore: which is for guarding a resource?", "The mutex: it has an owner and priority inheritance. A binary semaphore is for signaling events."),
            ("Can you take a FreeRTOS mutex inside an ISR?", "No. Mutexes can't be used from ISRs.")),

        L("rtos-priority-inversion", Rtos, "Priority inversion",
            "A high-priority task waits on a lock a low-priority task holds, while a medium task keeps the low one from running, so the high task effectively waits on the medium one. Priority inheritance fixes it by lifting the lock holder's priority.",
            "Reproduce inversion with three tasks and a binary semaphore, then switch to a mutex and measure the high task's wait.",
            ("What is priority inversion?", "A high-priority task waits on a lock held by a low one, while a medium task preempts the low one, so the high task waits on the medium."),
            ("Which 1997 mission was hit by priority inversion?", "Mars Pathfinder. Turning on priority inheritance for the mutex fixed it.")),

        L("rtos-task-notify", Rtos, "Task notifications",
            "Every FreeRTOS task has built-in notification values. Signaling a task directly is faster and lighter than a semaphore or queue and needs no extra object, but only one task can receive each notification.",
            "Replace an ISR-to-task binary semaphore with vTaskNotifyGiveFromISR and ulTaskNotifyTake.",
            ("Why use a task notification instead of a binary semaphore from an ISR?", "It's faster and needs no separate object or RAM."),
            ("What's the main limit of task notifications?", "Only the one task being notified can receive it.")),

        L("rtos-stack-sizing", Rtos, "Sizing task stacks",
            "Each task has its own stack, and too small corrupts memory quietly. The high-water mark shows the least free stack a task has had, and FreeRTOS can check for overflow at each context switch.",
            "Print every task's high-water mark after a stress run and trim stacks that never come close.",
            ("What does uxTaskGetStackHighWaterMark return?", "The least free stack the task has had: in words on standard FreeRTOS, in bytes on ESP-IDF."),
            ("What do configCHECK_FOR_STACK_OVERFLOW 1 and 2 check?", "1 checks the stack pointer at a context switch. 2 also checks that a fill pattern at the end of the stack is intact.")),

        L("esp32-dual-core", Rtos, "FreeRTOS on the dual-core ESP32",
            "ESP-IDF runs FreeRTOS across both cores. You can pin tasks to a core, and Wi-Fi traditionally runs on core 0. Code that has to run while flash is busy, such as some ISRs, must live in IRAM.",
            "Pin a time-critical task to core 1 and log which core each task runs on with xPortGetCoreID.",
            ("Why mark an ESP32 ISR with IRAM_ATTR?", "So it runs from internal RAM and keeps working while the flash cache is off, such as during flash writes."),
            ("What does xTaskCreatePinnedToCore do?", "Creates a task that only ever runs on the core you name.")),

        L("debug-hardfault", Debugging, "Reading a HardFault",
            "On a fault the core stacks registers, including the PC of the instruction that failed. The fault status registers say why: bus error, bad memory access, usage fault, with the bad address when it's valid.",
            "Write a HardFault handler that prints the stacked PC and CFSR, then trigger a fault by calling through a null function pointer.",
            ("After a HardFault, where do you find the instruction that failed?", "The stacked PC in the exception frame, on the MSP or PSP depending on bit 2 of EXC_RETURN in LR."),
            ("Which register says why a Cortex-M3 or M4 faulted?", "CFSR, the Configurable Fault Status Register; BFAR or MMFAR holds the bad address when valid.")),

        L("debug-swd", Debugging, "SWD, JTAG and SWO",
            "SWD needs two signal pins where JTAG needs four or five. SWO adds a one-wire trace output from the ITM, so you can log printf-style messages without a UART.",
            "Route printf to ITM port 0 and read it over SWO in your debugger.",
            ("How many signal pins does SWD use versus JTAG?", "SWD: 2 (SWDIO, SWCLK). JTAG: 4 or 5 (TCK, TMS, TDI, TDO, optional TRST)."),
            ("What is SWO used for?", "Trace output from the ITM, such as printf-style logging without a UART.")),

        L("debug-logic-analyzer", Debugging, "Logic analyzer or scope",
            "A logic analyzer shows many digital lines over time and decodes protocols. A scope shows the analog shape: ringing, slow edges, voltage levels and noise. Toggling a spare pin is a cheap way to time code.",
            "Toggle a spare GPIO around an ISR and measure how long it runs and how often.",
            ("Rule of thumb for a logic analyzer's sample rate?", "At least four times the fastest signal, more for reliable decoding."),
            ("When do you need a scope instead of a logic analyzer?", "When the analog shape matters: ringing, slow edges, voltage levels or noise.")),

        L("power-sleep-modes", Power, "Sleep, stop and standby",
            "Sleep stops the core but keeps peripherals running. Stop mode halts most clocks but keeps RAM. Standby turns off almost everything and loses RAM. WFI puts the core to sleep until an interrupt arrives.",
            "Measure your board's current in run, sleep and stop mode with a multimeter or power profiler.",
            ("Which STM32 low-power mode keeps RAM but stops most clocks?", "Stop mode. Standby loses RAM, apart from the backup domain."),
            ("What does the WFI instruction do?", "Puts the core to sleep until an interrupt wakes it.")),

        L("power-budget", Power, "Working out battery life",
            "Average current is each state's current weighted by its share of time, and sleep current often dominates over a long life. Floating input pins and forgotten peripherals are the usual leaks.",
            "Write a power budget for a sensor that wakes once a minute, and set every unused pin to analog.",
            ("A device draws 10 mA for 1 s each minute and 10 µA the rest of the time. Average current?", "About 10 × 1/60 + 0.01 × 59/60, roughly 0.18 mA."),
            ("Why do floating GPIO inputs waste power in sleep?", "The input buffer switches on noise and draws current. Set unused pins to analog or pull them.")),

        L("test-unit-host", Tools, "Unit testing firmware on your PC",
            "Logic that doesn't touch registers can be tested on a PC in seconds. Keep register access behind a thin hardware layer you can fake, and test the logic above it with a framework like Unity or CppUTest.",
            "Pull one parser or state machine out of your firmware and test it on your PC with Unity.",
            ("What makes embedded C unit-testable on a PC?", "Keeping logic apart from register access, behind a thin hardware layer you can fake."),
            ("Name two C unit test frameworks used in embedded work.", "Unity (often with Ceedling) and CppUTest.")),

        L("test-static-analysis", Tools, "Warnings, static analysis and MISRA",
            "Turning on -Wall -Wextra and treating warnings as errors catches a lot. Static analyzers like cppcheck or clang-tidy find more. MISRA C is a rule set that restricts risky C in safety-critical code.",
            "Build your project with -Wall -Wextra -Wconversion and fix the five most common warnings.",
            ("What is MISRA C?", "Coding guidelines that ban or restrict risky C, such as dynamic memory and some implicit conversions, for safety-critical code."),
            ("What does -Wconversion warn about?", "Implicit conversions that can change a value, such as int to uint8_t or signed to unsigned.")),

        L("build-linker-script", Tools, "Linker scripts",
            "The linker script lists memory regions (MEMORY) and places sections in them (SECTIONS). It's how you put a buffer in a specific RAM block, reserve space for a bootloader or keep data at a fixed address.",
            "Put a DMA buffer in a separate RAM region with a section attribute and a matching output section.",
            ("How do you place a buffer in a specific RAM region with GCC?", "Give it __attribute__((section(\".name\"))) and add a matching output section in the linker script, placed in that MEMORY region."),
            ("What do the MEMORY and SECTIONS blocks of a linker script do?", "MEMORY names the flash and RAM regions with their sizes. SECTIONS says which input sections go where.")),

        L("boot-bootloader", Boot, "Jumping from a bootloader to the app",
            "A bootloader checks the application, then hands over: it loads the app's initial stack pointer, points VTOR at the app's vector table and jumps to its reset handler. Peripherals and interrupts should be left as the app expects to find them.",
            "Write the jump: read the stack pointer and reset vector from the app's address, set VTOR, set MSP, branch.",
            ("What must a Cortex-M bootloader set before jumping to the app?", "The main stack pointer from the app's vector table and VTOR to that table, then branch to its reset handler, with interrupts and peripherals left clean."),
            ("Why does the app's vector table need VTOR moved?", "Interrupts look up handlers through VTOR, which would still point at the bootloader's table.")),

        L("boot-ota", Boot, "Safe firmware updates",
            "Two image slots let a device keep a known-good image while it writes a new one, and fall back if the new one won't boot. A CRC catches corruption; a signature proves you built the image.",
            "Sketch an A/B update flow with a boot-attempt counter that rolls back after three failed starts.",
            ("Why keep two image slots (A and B) for updates?", "So the device always has a known-good image to fall back to if the new one fails to boot or verify."),
            ("What does signing an image protect against that a CRC doesn't?", "Running an image someone else built or tampered with. A CRC only catches accidental corruption.")),

        L("design-state-machines", Design, "State machines for protocols and modes",
            "Writing a handler as states and events makes each state deal only with what's valid there, and makes timeouts and unexpected input explicit. Tables of transitions keep big machines readable and testable.",
            "Rewrite a nested if/else protocol handler as an enum of states with a switch on events.",
            ("Why write a protocol handler as a state machine?", "Each state handles only the events valid there, so unexpected input and timeouts are explicit and testable."),
            ("What does a table-driven state machine store per row?", "Current state, event, next state and the action to run.")),

        L("design-ring-buffer", Design, "Lock-free ring buffers",
            "With one producer and one consumer, a ring buffer needs no lock: each side only writes its own index. A power-of-two size turns the wrap into a mask. It's the standard way to pass bytes from a UART ISR to the main loop.",
            "Write a 64-byte ring buffer for UART receive, filled in the ISR and drained in the main loop.",
            ("Why is a single-producer, single-consumer ring buffer safe between an ISR and the main loop without a lock?", "Each side writes only its own index. Write the data before updating the index, and keep index writes atomic."),
            ("Why make a ring buffer's size a power of two?", "The wrap becomes a mask, i & (N - 1), instead of a modulo or a branch.")),

        L("design-fixed-point", Design, "Fixed-point math",
            "Without an FPU, fixed-point math is much faster and fully predictable. Q15 keeps 15 fractional bits in an int16; a multiply needs a 32-bit product and a shift back, with rounding and saturation.",
            "Implement a Q15 multiply with rounding and saturation and test it against float results.",
            ("How do you multiply two Q15 numbers?", "Multiply into 32 bits, then shift right by 15, rounding and saturating as needed."),
            ("Why use fixed point on an MCU?", "On cores without an FPU it's much faster, and results are deterministic.")),

        L("sensor-imu-fusion", Design, "Fusing gyro and accelerometer",
            "A gyro is smooth but drifts; an accelerometer doesn't drift but is noisy and fooled by motion. A complementary filter trusts the gyro over short spans and the accelerometer over long ones. A Kalman filter does the same with tuned noise models.",
            "Log raw gyro and accel tilt, then add a complementary filter and plot all three.",
            ("Why fuse a gyro and an accelerometer for tilt?", "The gyro drifts and the accelerometer is noisy and fooled by motion, so trust the gyro short term and the accelerometer long term."),
            ("What's the complementary filter update?", "angle = a × (angle + gyro × dt) + (1 − a) × accel_angle, with a near 0.98.")),
    ];

    public static SkillLesson? Find(string? key) => key is null ? null : Lessons.FirstOrDefault(l => l.Key == key);
}
