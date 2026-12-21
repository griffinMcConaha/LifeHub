namespace LifeHub.Core.LifeOs;

/// <summary>
/// The focused path (decision 073): eight longer FreeRTOS lessons that build on each other, each one
/// adding a step to one project, a sensor logger on an ESP32 (an STM32 works too). Keys are stored with
/// your history, so never change one; reword freely. Card fronts must not repeat any in <see cref="EmbeddedTrack"/>.
/// </summary>
public static class FreeRtosPath
{
    public const string Area = "FreeRTOS in depth";

    /// <summary>Minutes a path lesson is logged as unless you say otherwise: they take about half an hour.</summary>
    public const int LessonMinutes = 30;

    private static SkillLesson L(string key, string title, string summary, LessonSection[] sections, string build, params (string Front, string Back)[] cards) =>
        new(key, Area, title, summary, build, [.. cards.Select(c => new LessonCard(c.Front, c.Back))], sections, LessonMinutes);

    private static LessonSection S(string heading, string text, string? code = null) => new(heading, text, code);

    public static IReadOnlyList<SkillLesson> Lessons { get; } =
    [
        L("frt-tasks", "Tasks, states and the scheduler",
            "A FreeRTOS task is a function with its own stack and a priority. At every tick and every time a task blocks or wakes, the scheduler runs the highest-priority task that is Ready. Almost all of good RTOS design follows from that one rule.",
            [
                S("The four states",
                    "Running is the one task on the CPU (one per core on the dual-core ESP32). Ready means it could run but something of equal or higher priority is. Blocked means it's waiting for time to pass or for an event (a queue, a semaphore, a notification), with an optional timeout. Suspended means it was parked by vTaskSuspend and won't run until resumed. A blocked task costs no CPU at all, which is the whole point."),
                S("Creating a task",
                    "You give the function, a name for debugging, a stack size, a parameter, a priority and a handle. On ESP-IDF the stack size is in bytes; on standard FreeRTOS (an STM32 with CubeMX) it's in words, so 2048 means 8 KB there. On ESP-IDF, xTaskCreatePinnedToCore also picks the core.",
                    """
                    static void blink_task(void *arg) {
                        for (;;) {
                            gpio_set_level(LED, 1); vTaskDelay(pdMS_TO_TICKS(100));
                            gpio_set_level(LED, 0); vTaskDelay(pdMS_TO_TICKS(900));
                        }
                    }
                    xTaskCreate(blink_task, "blink", 2048, NULL, 2, NULL);
                    """),
                S("Choosing priorities",
                    "Give higher priority to work with tighter deadlines, not to work that feels important. A task that reacts to a button within a few milliseconds outranks a task that logs once a second. Keep most tasks at a few distinct levels, and make sure every task blocks on something so lower ones get to run."),
                S("The usual bug",
                    "A task with a loop that never blocks (polling a flag, spinning on a peripheral) starves everything below it. On ESP-IDF that includes the idle task, and the task watchdog then resets the chip with \"task_wdt: Task watchdog got triggered\"."),
            ],
            "Project step 1: on your ESP32, create a blink task at priority 2 and a \"sensor\" task at priority 3 that prints a fake reading every 500 ms. Then remove the vTaskDelay from the sensor task and watch the blink stop and the watchdog fire. Done when you can explain the reset from the log.",
            ("What are the four FreeRTOS task states?", "Running, Ready, Blocked (waiting for time or an event) and Suspended (parked until resumed)."),
            ("Which task does the scheduler choose at each switch?", "The highest-priority task that is Ready; equal priorities share the CPU tick by tick."),
            ("On ESP-IDF, what unit is the stack size in xTaskCreate, and on standard FreeRTOS?", "Bytes on ESP-IDF; words on standard FreeRTOS, so 2048 is 8 KB on a 32-bit MCU."),
            ("Why should you set priority by deadline rather than importance?", "The scheduler only cares who's Ready and highest. The task with the tightest timing needs to win, or it misses its deadline behind slower work."),
            ("Why does an ESP32 reset when a high-priority task never blocks?", "The idle task never runs, so it can't feed the task watchdog, which then triggers a reset.")),

        L("frt-timing", "Ticks, delays and periodic work",
            "FreeRTOS measures time in ticks. vTaskDelay waits a number of ticks from now; vTaskDelayUntil (xTaskDelayUntil in newer versions) wakes at a fixed period no matter how long the work took. Software timers run short callbacks in a separate task.",
            [
                S("Ticks",
                    "The tick interrupt fires configTICK_RATE_HZ times a second: 100 by default on ESP-IDF, often 1000 on STM32. Always convert with pdMS_TO_TICKS(ms). At 100 Hz, pdMS_TO_TICKS(5) is 0, which means \"don't wait at all\", and a delay of 1 tick can be anything from just over 0 to 10 ms depending on where in the tick you were."),
                S("Delay versus delay-until",
                    "vTaskDelay(100 ms) after 30 ms of work gives a 130 ms period, and the error adds up. vTaskDelayUntil keeps a wake time and adds the period each loop, so the average period is exact.",
                    """
                    TickType_t last = xTaskGetTickCount();
                    for (;;) {
                        read_sensor();                       // takes a variable time
                        vTaskDelayUntil(&last, pdMS_TO_TICKS(500));
                    }
                    """),
                S("Software timers",
                    "xTimerCreate makes a one-shot or auto-reload timer whose callback runs in the timer service (daemon) task, not in an interrupt. Callbacks must be short and must never block, because every timer shares that one task. Use them for timeouts and occasional jobs, not for a fast control loop."),
                S("The usual bug",
                    "Blocking inside a timer callback (a long printf, a queue send with a timeout) delays every other timer in the system."),
            ],
            "Project step 2: change the sensor task to vTaskDelayUntil with a 500 ms period, print xTaskGetTickCount each loop, and add a random 0 to 200 ms busy-wait to the work. Compare the drift with vTaskDelay. Then add a one-shot software timer that turns the LED on for 2 s when the reading crosses a threshold.",
            ("Why is pdMS_TO_TICKS(5) a trap at a 100 Hz tick?", "It rounds down to 0 ticks, so the task doesn't wait at all."),
            ("Why does vTaskDelay in a loop drift while vTaskDelayUntil doesn't?", "vTaskDelay counts from when it's called, so the work time adds to every period; vTaskDelayUntil counts from the previous wake time."),
            ("Where do software timer callbacks run?", "In the timer service (daemon) task, not in an interrupt."),
            ("Why must a software timer callback never block?", "All timers share the one daemon task, so a blocking callback delays every other timer."),
            ("How long can a 1-tick vTaskDelay actually last?", "Anywhere from almost nothing to a full tick period, depending on how far into the current tick it was called.")),

        L("frt-queues", "Passing data between tasks with queues",
            "A queue is a fixed-size FIFO of fixed-size items that FreeRTOS copies in and out. It's the safe default for moving data between tasks: the sender and receiver never touch the same memory, and either side can block with a timeout.",
            [
                S("How it works",
                    "xQueueCreate(length, item_size) reserves length × item_size bytes. xQueueSend copies the item in; xQueueReceive copies it out. If the queue is full, the sender blocks up to its timeout; if empty, the receiver does. A receiver blocked on an empty queue costs no CPU, which makes the queue the natural shape for a \"consumer\" task.",
                    """
                    typedef struct { uint32_t t_ms; float temp; } reading_t;
                    QueueHandle_t q = xQueueCreate(16, sizeof(reading_t));

                    // producer
                    reading_t r = { now_ms(), read_temp() };
                    if (xQueueSend(q, &r, pdMS_TO_TICKS(10)) != pdPASS) dropped++;

                    // consumer
                    reading_t in;
                    if (xQueueReceive(q, &in, portMAX_DELAY) == pdPASS) log_reading(&in);
                    """),
                S("Sizing and timeouts",
                    "Size the queue for the longest burst the consumer can fall behind by, not the average. Decide what happens when it's full: block (slow the producer), drop and count, or overwrite (xQueueOverwrite on a length-1 queue for \"latest value only\"). Waiting forever (portMAX_DELAY) is fine for a consumer; for a producer it can freeze a task that should keep running."),
                S("Big data",
                    "Copying is cheap for small structs. For large buffers, queue a pointer instead, and make ownership explicit: the sender doesn't touch the buffer again until the receiver gives it back, often through a second queue of free buffers."),
                S("The usual bug",
                    "Ignoring the return value of xQueueSend. When the queue is full with a zero timeout, the item is silently lost."),
            ],
            "Project step 3: split the sensor task into a producer (reads every 500 ms) and a logger task (prints whatever arrives) joined by a queue of 8 readings. Make the logger slow (a 2 s delay per item) and count drops on the producer side. Done when the drop count matches what you'd predict.",
            ("Does a FreeRTOS queue store items by copy or by reference?", "By copy: each send copies the whole item in and each receive copies it out."),
            ("How should you size a queue?", "For the worst burst the consumer can fall behind by, not the average rate."),
            ("What does xQueueOverwrite do, and when is it useful?", "On a length-1 queue it replaces the item even if full, giving a \"latest value\" mailbox."),
            ("When should you queue a pointer instead of the data?", "For large buffers, as long as ownership is clear and the sender doesn't reuse the buffer until the receiver is done."),
            ("What happens to an item when xQueueSend times out?", "It isn't sent. The call returns errQUEUE_FULL, and unless you check the return value, the data is lost silently.")),

        L("frt-isr", "From an interrupt to a task",
            "Interrupt handlers should do as little as possible: capture the data, wake a task and leave. The task then does the slow work at a normal priority. This is called deferred interrupt processing, and it keeps interrupt latency low for everything else.",
            [
                S("FromISR calls",
                    "Inside an ISR, only the API functions ending in FromISR are allowed, and they never block. They take a pointer to a flag that becomes true if a task of higher priority than the one interrupted was woken. Passing it to portYIELD_FROM_ISR switches to that task as the interrupt returns, instead of at the next tick.",
                    """
                    static TaskHandle_t button_task;

                    void IRAM_ATTR button_isr(void *arg) {
                        BaseType_t woken = pdFALSE;
                        vTaskNotifyGiveFromISR(button_task, &woken);
                        portYIELD_FROM_ISR(woken);
                    }

                    static void button_task_fn(void *arg) {
                        for (;;) {
                            ulTaskNotifyTake(pdTRUE, portMAX_DELAY);   // sleeps until the ISR fires
                            handle_press();
                        }
                    }
                    """),
                S("Which interrupts may call FreeRTOS",
                    "On Cortex-M (your STM32), interrupts with a priority numerically below configMAX_SYSCALL_INTERRUPT_PRIORITY (that is, more urgent) are never masked by FreeRTOS and must not call any FreeRTOS function, FromISR or not. Doing so corrupts the kernel at random. The default priority for STM32 HAL interrupts is often 0, the most urgent, so this bites people. On ESP32, put handlers that run while flash is busy in IRAM (IRAM_ATTR)."),
                S("Notification, semaphore or queue",
                    "A direct-to-task notification is the lightest way to say \"something happened\" to one task. Use a queue from the ISR when you need to pass data, such as a received byte, and a semaphore when more than one task might take the signal."),
                S("The usual bug",
                    "Doing the work in the ISR (printing, I2C reads, floating point on some ports) or calling a non-FromISR function there."),
            ],
            "Project step 4: wire a button to a GPIO with an interrupt on the falling edge. The ISR only notifies a button task, which debounces in software (ignore presses within 50 ms) and sends a \"marker\" reading into the logger's queue. Done when holding the button never shows a burst of presses.",
            ("What is deferred interrupt processing?", "The ISR captures the event and wakes a task; the task does the slow work at task level."),
            ("What does portYIELD_FROM_ISR do with the woken flag?", "If a higher-priority task was woken, it switches to that task right as the ISR returns instead of waiting for the next tick."),
            ("On Cortex-M, which interrupts must never call FreeRTOS functions?", "Any with a priority more urgent (numerically lower) than configMAX_SYSCALL_INTERRUPT_PRIORITY, because FreeRTOS never masks them."),
            ("When would an ISR use a queue instead of a task notification?", "When it has to pass data, such as received bytes, or more than one task might handle the event."),
            ("Why does an ESP32 GPIO handler often need IRAM_ATTR?", "Code in flash can't run while flash is busy (being written, for example); IRAM code can, so the interrupt isn't delayed or crashed.")),

        L("frt-sharing", "Sharing resources safely",
            "When two tasks use the same thing, such as an I2C bus, a UART or a struct, you need mutual exclusion. A mutex is the usual answer; a critical section is for a handful of instructions; and often the best fix is to give the resource to one task and send it requests.",
            [
                S("Mutexes",
                    "xSemaphoreCreateMutex gives a lock with an owner. Only the task that took it may give it back, and while a higher-priority task waits on it, the holder runs at that higher priority (priority inheritance). That's what prevents priority inversion. Take it with a timeout and handle failure, so a stuck task shows up as an error instead of a freeze.",
                    """
                    if (xSemaphoreTake(i2c_mutex, pdMS_TO_TICKS(50)) == pdTRUE) {
                        i2c_read(SENSOR_ADDR, buf, 6);
                        xSemaphoreGive(i2c_mutex);
                    } else {
                        log_error("i2c busy");
                    }
                    """),
                S("Critical sections",
                    "taskENTER_CRITICAL / taskEXIT_CRITICAL mask interrupts (up to the syscall priority) so nothing can interrupt a few lines, such as updating two related variables. On the dual-core ESP32 the macros take a spinlock too: portENTER_CRITICAL(&mux). Keep them a few microseconds long: no printing, no waiting, no API calls that block."),
                S("Gatekeeper tasks",
                    "Instead of locking the UART everywhere, make one logger task the only one that touches it, and have everyone else send it messages. No locks, no inversion, and the order of output is clear. Your logger task from step 3 is already a gatekeeper."),
                S("Deadlock",
                    "If task A holds lock 1 and waits for lock 2 while task B holds lock 2 and waits for lock 1, both wait forever. The fix is to always take locks in the same order, or not to hold one while taking another."),
            ],
            "Project step 5: add a second task that reads another register on the same I2C sensor (or a second fake device) and protect the bus with a mutex. Then deliberately take two mutexes in opposite orders in two tasks and watch them deadlock; fix it by ordering the locks.",
            ("What two things does a FreeRTOS mutex have that a binary semaphore lacks?", "An owner (only the taker may give it) and priority inheritance."),
            ("Why take a mutex with a timeout instead of portMAX_DELAY?", "So a stuck or forgotten lock shows up as an error you can log instead of a silent freeze."),
            ("What may you do inside taskENTER_CRITICAL?", "Only a few fast instructions: no blocking calls, no printing, nothing that waits."),
            ("What is a gatekeeper task?", "The one task allowed to use a resource; others send it requests, so the resource needs no lock."),
            ("How do you prevent deadlock between two mutexes?", "Always take them in the same order everywhere, or never hold one while taking another.")),

        L("frt-events", "Waiting on several things with event groups",
            "An event group is a set of bits that tasks can set, clear and wait on. A task can wait until any bit or all of a set of bits is set, which a queue or semaphore can't do. It's the tool for \"start logging once Wi-Fi is up and the SD card is mounted\".",
            [
                S("Setting and waiting",
                    "xEventGroupSetBits sets bits and wakes every task whose condition is now met. xEventGroupWaitBits waits for any or all of a mask, can clear the bits on the way out, and returns the bits as they were, so you can tell what happened, including a timeout.",
                    """
                    #define WIFI_UP  BIT0
                    #define SD_READY BIT1

                    EventBits_t bits = xEventGroupWaitBits(ev, WIFI_UP | SD_READY,
                                          pdFALSE,  /* don't clear */
                                          pdTRUE,   /* wait for all */
                                          pdMS_TO_TICKS(10000));
                    if ((bits & (WIFI_UP | SD_READY)) != (WIFI_UP | SD_READY)) {
                        log_error("startup timed out");
                    }
                    """),
                S("Events versus notifications",
                    "A task notification wakes exactly one task and is the cheaper choice for a single signal. An event group can wake many tasks at once and lets one task wait on a combination. ESP-IDF's Wi-Fi examples use an event group for exactly this reason."),
                S("From an interrupt",
                    "xEventGroupSetBitsFromISR doesn't set the bits directly: it posts a request to the timer service task, which sets them. So it needs software timers enabled and it's a little slower; if one task is waiting, a notification is better."),
                S("The usual bug",
                    "Waiting for \"all\" with clear-on-exit in two tasks: the first one to wake clears the bits and the second waits forever."),
            ],
            "Project step 6: add a \"ready\" event group. The sensor task sets SENSOR_OK after its first good reading, a fake storage task sets STORE_OK after a 3 s pretend mount, and the logger waits for both (10 s timeout) before logging anything. Done when you can make it time out on purpose.",
            ("What can an event group do that a semaphore can't?", "Let a task wait for any or all of several conditions at once, and wake several tasks together."),
            ("What does xEventGroupWaitBits return?", "The event bits at the moment it returned, so you can tell which condition (or a timeout) ended the wait."),
            ("How does xEventGroupSetBitsFromISR actually set the bits?", "It posts a request to the timer service task, which sets them, so it needs software timers enabled."),
            ("Notification or event group for one ISR signaling one task?", "A notification: it's lighter and faster when only one task waits."),
            ("Why can two tasks waiting on the same bits with clear-on-exit hang?", "The first to wake clears the bits, so the second never sees them set.")),

        L("frt-memory", "Memory: heaps, static allocation and stacks",
            "Every task, queue, semaphore and timer needs RAM, either from the FreeRTOS heap or from memory you provide. On a small MCU, running out shows up as a creation call returning NULL, or worse, as a stack overflow that corrupts something else.",
            [
                S("Where objects come from",
                    "xTaskCreate and friends allocate from the FreeRTOS heap. Standard FreeRTOS offers heap_1 to heap_5; heap_4 (first fit, joins free blocks) is the usual choice. ESP-IDF replaces them with its own capability-based heap, and heap_caps_get_free_size shows what's left. The static versions (xTaskCreateStatic, xQueueCreateStatic) take memory you declare, so the linker tells you at build time if it doesn't fit."),
                S("Stacks",
                    "Each task's stack holds its local variables, call chain and, on a switch, its saved registers. uxTaskGetStackHighWaterMark reports the least free stack the task has ever had. Run the system hard, read every task's mark, and trim stacks that never come close while growing any under about 20 percent free.",
                    """
                    UBaseType_t free_bytes = uxTaskGetStackHighWaterMark(NULL);  // bytes on ESP-IDF
                    ESP_LOGI(TAG, "logger stack low point: %u", free_bytes);
                    """),
                S("Catching overflow",
                    "configCHECK_FOR_STACK_OVERFLOW 2 fills the end of each stack with a pattern and checks it at every context switch, calling vApplicationStackOverflowHook if it's damaged. It's cheap enough to leave on during development. It can still miss an overflow that jumps past the pattern, so the high-water mark is your real margin."),
                S("The usual bug",
                    "Creating and deleting tasks or queues while running, which fragments the heap until a later creation fails. Create everything at startup and keep it."),
            ],
            "Project step 7: print the high-water mark of every task you've made after 5 minutes of button mashing, plus the free heap. Shrink any stack that never used more than half, then add a 1 KB local array to the logger and watch the overflow hook catch it.",
            ("Which standard FreeRTOS heap scheme is the usual default, and why?", "heap_4: first fit, and it joins adjacent free blocks, which limits fragmentation."),
            ("What's the benefit of xTaskCreateStatic?", "The memory is declared by you, so if it doesn't fit, you find out at link time instead of at run time."),
            ("What does configCHECK_FOR_STACK_OVERFLOW 2 add over 1?", "It also checks a fill pattern at the end of the stack, catching overflows that unwound before the switch."),
            ("How much free stack should a task keep at its worst point?", "A healthy margin, about 20 percent or more, measured with the high-water mark under heavy load."),
            ("Why avoid creating and deleting tasks at run time on a small MCU?", "It fragments the heap, so a later allocation can fail even though enough total memory is free.")),

        L("frt-debugging", "Seeing what the system is doing",
            "Most RTOS bugs are timing bugs: a task starves, a deadline slips, two tasks deadlock. You find them by measuring, not by reading code: run-time stats show who uses the CPU, trace tools show the order of events, and watchdogs turn silent hangs into loud resets.",
            [
                S("Run-time stats",
                    "With run-time stats and the trace facility enabled (CONFIG_FREERTOS_GENERATE_RUN_TIME_STATS and CONFIG_FREERTOS_USE_TRACE_FACILITY in ESP-IDF's menuconfig), vTaskGetRunTimeStats prints each task's share of CPU time and vTaskList prints state, priority and stack low point. A task at 90 percent that should be waiting most of the time is your starvation bug.",
                    """
                    static char buf[1024];
                    vTaskList(buf);          ESP_LOGI(TAG, "\n%s", buf);
                    vTaskGetRunTimeStats(buf); ESP_LOGI(TAG, "\n%s", buf);
                    """),
                S("Tracing",
                    "Toggling a spare GPIO at the start and end of an ISR or a task's work, and watching it on a logic analyzer, measures latency and jitter directly, with almost no overhead. For a full timeline of switches, Percepio Tracealyzer and SEGGER SystemView record every kernel event."),
                S("Watchdogs",
                    "ESP-IDF's task watchdog resets the chip if a subscribed task (the idle task by default) doesn't check in in time. Subscribe your own important tasks with esp_task_wdt_add and reset it from their loop, so a stuck task becomes a reset with a log line naming it instead of a device that looks alive and does nothing."),
                S("Designing for it",
                    "Give every blocking call a timeout and log when it expires, name every task, and keep a counter of dropped items. Then a field bug arrives with evidence."),
            ],
            "Project step 8 (the finish): add a stats task that every 10 s prints vTaskList, the run-time stats, the drop counter and free heap. Subscribe the logger to the task watchdog, then make it hang on purpose and read the reset reason. Toggle a GPIO in the button ISR and measure press-to-task latency with your logic analyzer.",
            ("What does vTaskGetRunTimeStats show?", "Each task's total run time and its percentage of CPU time since startup."),
            ("How can a spare GPIO measure interrupt-to-task latency?", "Set it in the ISR and clear it when the task starts handling; the pulse width on a logic analyzer is the latency."),
            ("Why subscribe your own tasks to the ESP-IDF task watchdog?", "A stuck task then causes a logged reset naming it, instead of a device that looks alive but does nothing."),
            ("Which tools record a full timeline of FreeRTOS context switches?", "Percepio Tracealyzer and SEGGER SystemView."),
            ("Why give every blocking call a timeout in production code?", "So a hang turns into a logged error you can find, rather than a silent freeze.")),
    ];

    public static SkillLesson? Find(string? key) => key is null ? null : Lessons.FirstOrDefault(l => l.Key == key);
}

/// <summary>The built-in lessons the daily skill walks through, in order.</summary>
public static class LearningTracks
{
    /// <summary>
    /// The focused FreeRTOS path first, then the broad survey without its own short RTOS lessons, which
    /// the path covers in more depth (decision 073).
    /// </summary>
    public static IReadOnlyList<SkillLesson> Default { get; } =
        [.. FreeRtosPath.Lessons, .. EmbeddedTrack.Lessons.Where(l => l.Area != EmbeddedTrack.Rtos)];
}
