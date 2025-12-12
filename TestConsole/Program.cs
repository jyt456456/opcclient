using Opc.Ua;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace OpcUaClientApp
{
    class Program
    {
        private static OpcUaClientHelper _client;
        private static readonly string DefaultServerUrl = "opc.tcp://127.0.0.1:4840/UniScanTM";
        //private static readonly string DefaultServerUrl = "opc.tcp://unieye-jyt:62541/AggregationServer";

        static async Task Main(string[] args)
        {
            Console.WriteLine("=== OPC UA Client Sample ===");
            Console.WriteLine();

            try
            {
                _client = new OpcUaClientHelper();
                await _client.InitializeAsync();

                // 데이터 변경 이벤트 핸들러 등록
                _client.DataValueChanged += Client_DataValueChanged;

                // 서버 연결
                string serverUrl = args.Length > 0 ? args[0] : DefaultServerUrl;
                Console.WriteLine($"서버 URL: {serverUrl}");
                Console.WriteLine();

                await _client.ConnectAsync(serverUrl);
                Console.WriteLine();

                bool running = true;
                while (running)
                {
                    PrintMenu();
                    var key = Console.ReadKey(true);
                    Console.WriteLine();

                    switch (key.Key)
                    {
                        case ConsoleKey.D1:
                        case ConsoleKey.NumPad1:
                            await BrowseServerAsync();
                            break;

                        case ConsoleKey.D2:
                        case ConsoleKey.NumPad2:
                            await ReadValuesAsync();
                            break;

                        case ConsoleKey.D3:
                        case ConsoleKey.NumPad3:
                            await WriteValueAsync();
                            break;

                        case ConsoleKey.D4:
                        case ConsoleKey.NumPad4:
                            await SubscribeToNodesAsync();
                            break;

                        case ConsoleKey.D5:
                        case ConsoleKey.NumPad5:
                            await ContinuousReadAsync();
                            break;

                        case ConsoleKey.D0:
                        case ConsoleKey.NumPad0:
                        case ConsoleKey.Escape:
                            running = false;
                            break;
                    }

                    Console.WriteLine();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"오류 발생: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }
            finally
            {
                _client?.Dispose();
                Console.WriteLine("클라이언트가 종료되었습니다.");
            }
        }

        /// <summary>
        /// 메뉴 출력
        /// </summary>
        private static void PrintMenu()
        {
            Console.WriteLine("========================================");
            Console.WriteLine("  메뉴를 선택하세요:");
            Console.WriteLine("  1. 서버 노드 브라우징");
            Console.WriteLine("  2. 값 읽기");
            Console.WriteLine("  3. 값 쓰기");
            Console.WriteLine("  4. 구독 (실시간 모니터링)");
            Console.WriteLine("  5. 연속 읽기 (5초간)");
            Console.WriteLine("  0. 종료");
            Console.WriteLine("========================================");
        }

        /// <summary>
        /// 서버 노드 브라우징
        /// </summary>
        private static async Task BrowseServerAsync()
        {
            Console.WriteLine("--- 서버 노드 브라우징 ---");

            // Objects 폴더 브라우징
            Console.WriteLine("\n[Objects 폴더]");
            var rootNodes = _client.Browse();
            foreach (var node in rootNodes)
            {
                Console.WriteLine($"  {node.DisplayName} ({node.NodeClass}) - {node.NodeId}");

                // 하위 노드 브라우징
                if (node.NodeClass == Opc.Ua.NodeClass.Object)
                {
                    try
                    {
                        var childNodes = _client.Browse(node.NodeId.ToString());
                        foreach (var child in childNodes)
                        {
                            Console.WriteLine($"    └─ {child.DisplayName} ({child.NodeClass}) - {child.NodeId}");

                            // 한 단계 더 브라우징
                            if (child.NodeClass == Opc.Ua.NodeClass.Object)
                            {
                                var grandChildNodes = _client.Browse(child.NodeId.ToString());
                                foreach (var grandChild in grandChildNodes)
                                {
                                    Console.WriteLine($"        └─ {grandChild.DisplayName} ({grandChild.NodeClass}) - {grandChild.NodeId}");
                                }
                            }
                        }
                    }
                    catch { }
                }
            }

            await Task.CompletedTask;
        }

        /// <summary>
        /// 값 읽기
        /// </summary>
        private static async Task ReadValuesAsync()
        {
            Console.WriteLine("--- 값 읽기 ---");

            var nodeIds = new[]
            {
                "ns=2;s=Temperature",
                "ns=2;s=Pressure",
                "ns=2;s=Humidity",
                "ns=2;s=Status",
                "ns=2;s=Counter"
            };

            Console.WriteLine();
            foreach (var nodeId in nodeIds)
            {
                try
                {
                    //var value = _client.ReadValue(nodeId);
                    DataValue dataValue = await _client.ReadValue(nodeId);                    
                    Console.WriteLine($"  {nodeId}: {dataValue.Value} (상태: {dataValue.StatusCode}, 시간: {dataValue.SourceTimestamp:HH:mm:ss.fff})");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  {nodeId}: 읽기 실패 - {ex.Message}");
                }
            }

            await Task.CompletedTask;
        }

        /// <summary>
        /// 값 쓰기
        /// </summary>
        private static async Task WriteValueAsync()
        {
            Console.WriteLine("--- 값 쓰기 ---");
            Console.WriteLine("  Status 노드에 값을 씁니다.");
            Console.Write("  새 상태 값 입력 (예: Running, Stopped, Paused): ");

            var newValue = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(newValue))
            {
                Console.WriteLine("  값이 입력되지 않았습니다.");
                return;
            }

            try
            {
                var success = _client.WriteValue("ns=2;s=Status", newValue);
                if (success)
                {
                    Console.WriteLine($"  값이 성공적으로 기록되었습니다: {newValue}");

                    // 확인을 위해 다시 읽기
                    var readBack = await _client.ReadValue("ns=2;s=Status");
                    Console.WriteLine($"  확인 - 현재 값: {readBack.Value}");
                }
                else
                {
                    Console.WriteLine("  값 쓰기 실패");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  오류: {ex.Message}");
            }

            await Task.CompletedTask;
        }

        /// <summary>
        /// 구독 (실시간 모니터링)
        /// </summary>
        private static async Task SubscribeToNodesAsync()
        {
            Console.WriteLine("--- 구독 (실시간 모니터링) ---");
            Console.WriteLine("  10초간 데이터 변경을 모니터링합니다...");
            Console.WriteLine();

            try
            {
                // 구독 생성
                _client.CreateSubscription(500);

                // 모니터링 항목 추가
                _client.AddMonitoredItem("ns=2;s=batchNo", 500);
                _client.AddMonitoredItem("ns=2;s=RollPosition", 500);
                _client.AddMonitoredItem("ns=2;s=avg", 500);
                _client.AddMonitoredItem("ns=2;s=time", 500);

                Console.WriteLine();
                Console.WriteLine("  데이터 변경 수신 중... (10초 후 자동 종료)");
                Console.WriteLine();

                // 무한 대기하면서 이벤트만 받기
                await Task.Delay(Timeout.Infinite);

                Console.WriteLine();
                Console.WriteLine("  모니터링 종료");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  오류: {ex.Message}");
            }
        }

        /// <summary>
        /// 연속 읽기
        /// </summary>
        private static async Task ContinuousReadAsync()
        {
            Console.WriteLine("--- 연속 읽기 (5초간) ---");
            Console.WriteLine();

            var nodeIds = new[]
            {
                "ns=2;s=Temperature",
                "ns=2;s=Counter"
            };

            var cts = new CancellationTokenSource(5000);

            try
            {
                while (!cts.Token.IsCancellationRequested)
                {
                    var values = _client.ReadValues(nodeIds);

                    Console.Write($"  [{DateTime.Now:HH:mm:ss.fff}] ");
                    foreach (var kvp in values)
                    {
                        var name = kvp.Key.Split('=')[1].Split(';')[0];
                        Console.Write($"{name}={kvp.Value.Value}  ");
                    }
                    Console.WriteLine();

                    await Task.Delay(500, cts.Token);
                }
            }
            catch (OperationCanceledException)
            {
                // 정상적인 취소
            }

            Console.WriteLine();
            Console.WriteLine("  연속 읽기 종료");
        }

        /// <summary>
        /// 데이터 변경 이벤트 핸들러
        /// </summary>
        private static void Client_DataValueChanged(object sender, DataValueChangedEventArgs e)
        {
            Console.WriteLine($"  [변경] {e.NodeId}: {e.Value.Value} (시간: {e.Timestamp:HH:mm:ss.fff})");
        }
    }
}
