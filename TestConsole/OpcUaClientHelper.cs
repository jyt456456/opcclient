using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Configuration;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;

namespace OpcUaClientApp
{
    /// <summary>
    /// OPC UA 클라이언트 헬퍼 클래스
    /// </summary>
    public class OpcUaClientHelper : IDisposable
    {
        private Session _session;
        private ApplicationConfiguration _config;
        private Subscription _subscription;
        private readonly string _applicationName;

        public event EventHandler<DataValueChangedEventArgs> DataValueChanged;
        public bool IsConnected => _session != null && _session.Connected;

        private string LogFilePath = "D:\\OpcUaLog.txt";

        /// <summary>
        /// 생성자
        /// </summary>
        public OpcUaClientHelper(string applicationName = "OPC UA Sample Client")
        {
            _applicationName = applicationName;
        }

        /// <summary>
        /// 클라이언트 초기화
        /// </summary>
        public async Task InitializeAsync()
        {
            var application = new ApplicationInstance
            {
                ApplicationName = _applicationName,
                ApplicationType = ApplicationType.Client,
                ConfigSectionName = "OpcUaClient"
            };

            _config = new ApplicationConfiguration
            {
                ApplicationName = _applicationName,
                ApplicationUri = Utils.Format("urn:{0}:OPCUASampleClient", System.Net.Dns.GetHostName()),
                ApplicationType = ApplicationType.Client,
                ProductUri = "http://opcfoundation.org/UA/SampleClient",

                SecurityConfiguration = new SecurityConfiguration
                {
                    ApplicationCertificate = new CertificateIdentifier
                    {
                        StoreType = CertificateStoreType.Directory,
                        StorePath = @".\Certificates\MachineDefault",
                        SubjectName = _applicationName
                    },
                    TrustedIssuerCertificates = new CertificateTrustList
                    {
                        StoreType = CertificateStoreType.Directory,
                        StorePath = @".\Certificates\Issuers"
                    },
                    TrustedPeerCertificates = new CertificateTrustList
                    {
                        StoreType = CertificateStoreType.Directory,
                        StorePath = @".\Certificates\Trusted"
                    },
                    RejectedCertificateStore = new CertificateTrustList
                    {
                        StoreType = CertificateStoreType.Directory,
                        StorePath = @".\Certificates\Rejected"
                    },
                    AutoAcceptUntrustedCertificates = true,
                    AddAppCertToTrustedStore = true
                },

                TransportConfigurations = new TransportConfigurationCollection(),
                TransportQuotas = new TransportQuotas { OperationTimeout = 15000 },

                ClientConfiguration = new ClientConfiguration
                {
                    DefaultSessionTimeout = 60000,
                    WellKnownDiscoveryUrls = new StringCollection
                    {
                        "opc.tcp://{0}:4840/UADiscovery"
                    }
                },

                TraceConfiguration = new TraceConfiguration()
            };

            await _config.ValidateAsync(ApplicationType.Client);

            application.ApplicationConfiguration = _config;

            bool haveAppCertificate = await application.CheckApplicationInstanceCertificatesAsync(false, 0);
            if (!haveAppCertificate)
            {
                Console.WriteLine("클라이언트 인증서를 생성합니다.");
            }

            _config.CertificateValidator.CertificateValidation += CertificateValidator_CertificateValidation;
        }

        /// <summary>
        /// 인증서 검증 콜백
        /// </summary>
        private void CertificateValidator_CertificateValidation(CertificateValidator validator, CertificateValidationEventArgs e)
        {
            // 모든 인증서 수락 (프로덕션 환경에서는 적절한 검증 필요)
            e.Accept = true;
        }

        /// <summary>
        /// 서버에 연결
        /// </summary>
        public async Task ConnectAsync(string endpointUrl)
        {
            if (_session != null && _session.Connected)
            {
                Console.WriteLine("이미 연결되어 있습니다.");
                return;
            }

            Console.WriteLine($"서버에 연결 중: {endpointUrl}");

            // 엔드포인트 선택
            // 1. 연결 생성

            var selectedEndpoint = await CoreClientUtils.SelectEndpointAsync(_config, endpointUrl, useSecurity: false);
            // 2) ReverseConnectManager (기본 연결에서도 Null 가능하지만 시그니처 맞추기 위해 생성)
            //var reverseManager = new ReverseConnectManager();


            // ReverseConnectManager 절대 사용 금지 (일반 연결)
            ReverseConnectManager reverseManager = null;

            var endpointConfiguration = EndpointConfiguration.Create(_config);
            var endpoint = new ConfiguredEndpoint(null, selectedEndpoint, endpointConfiguration);

            _session = await Session.CreateAsync(
            _config,
            reverseManager,
            endpoint,
            false, false,
            _applicationName,
            60000,
            new UserIdentity(new AnonymousIdentityToken()),
            preferredLocales: new List<string>(),
            ct: CancellationToken.None
        );

            _session.KeepAlive += Session_KeepAlive;

            Console.WriteLine($"연결 성공! 세션 ID: {_session.SessionId}");
        }

        /// <summary>
        /// Keep Alive 이벤트 핸들러
        /// </summary>
        private void Session_KeepAlive(ISession session, KeepAliveEventArgs e)
        {
            if (e.Status != null && ServiceResult.IsNotGood(e.Status))
            {
                Console.WriteLine($"연결 상태 이상: {e.Status}");
            }
        }

        /// <summary>
        /// 연결 해제
        /// </summary>
        public void Disconnect()
        {
            if (_subscription != null)
            {
                _session?.RemoveSubscriptionAsync(_subscription);
                _subscription = null;
            }

            if (_session != null)
            {
                _session.KeepAlive -= Session_KeepAlive;
                _session.CloseAsync();
                _session.Dispose();
                Console.WriteLine("연결이 해제되었습니다.");
            }
        }

        /// <summary>
        /// 노드 값 읽기
        /// </summary>
        public async Task<DataValue> ReadValue(string nodeId)
        {
            if (_session == null || !_session.Connected)
            {
                throw new InvalidOperationException("서버에 연결되어 있지 않습니다.");
            }

            var requestHeader = new RequestHeader
            {
                Timestamp = DateTime.UtcNow,
                TimeoutHint = 3000
            };

            var nodesToRead = new ReadValueIdCollection
            {
   new ReadValueId
            {
                NodeId = new NodeId(nodeId),
                AttributeId = Attributes.Value
            }
};



            //  var value = response.Results[0].Value;

            var response = await _session.ReadAsync(
           requestHeader,
           maxAge: 0,
           timestampsToReturn: TimestampsToReturn.Source,
           nodesToRead,
           CancellationToken.None
       );

            
            return response.Results[0];
        }

        /// <summary>
        /// 여러 노드 값 읽기
        /// </summary>
        public Dictionary<string, DataValue> ReadValues(IEnumerable<string> nodeIds)
        {
            if (_session == null || !_session.Connected)
            {
                throw new InvalidOperationException("서버에 연결되어 있지 않습니다.");
            }

            var nodesToRead = new ReadValueIdCollection();
            var nodeIdList = new List<string>(nodeIds);

            foreach (var nodeId in nodeIdList)
            {
                nodesToRead.Add(new ReadValueId
                {
                    NodeId = new NodeId(nodeId),
                    AttributeId = Attributes.Value
                });
            }

            _session.Read(
                null,
                0,
                TimestampsToReturn.Both,
                nodesToRead,
                out DataValueCollection results,
                out DiagnosticInfoCollection diagnosticInfos
            );

            var resultDict = new Dictionary<string, DataValue>();
            for (int i = 0; i < nodeIdList.Count; i++)
            {
                resultDict[nodeIdList[i]] = results[i];
            }

            return resultDict;
        }

        /// <summary>
        /// 노드 값 쓰기
        /// </summary>
        public bool WriteValue(string nodeId, object value)
        {
            if (_session == null || !_session.Connected)
            {
                throw new InvalidOperationException("서버에 연결되어 있지 않습니다.");
            }

            var nodeToWrite = new WriteValue
            {
                NodeId = new NodeId(nodeId),
                AttributeId = Attributes.Value,
                Value = new DataValue(new Variant(value))
            };

            _session.Write(
                null,
                new WriteValueCollection { nodeToWrite },
                out StatusCodeCollection results,
                out DiagnosticInfoCollection diagnosticInfos
            );

            return StatusCode.IsGood(results[0]);
        }

        /// <summary>
        /// 서버 노드 브라우징
        /// </summary>
        public ReferenceDescriptionCollection Browse(string nodeId = null)
        {
            if (_session == null || !_session.Connected)
            {
                throw new InvalidOperationException("서버에 연결되어 있지 않습니다.");
            }

            var nodeToBrowse = string.IsNullOrEmpty(nodeId)
                ? ObjectIds.ObjectsFolder
                : new NodeId(nodeId);

            _session.Browse(
                null,
                null,
                nodeToBrowse,
                0u,
                BrowseDirection.Forward,
                ReferenceTypeIds.HierarchicalReferences,
                true,
                (uint)NodeClass.Variable | (uint)NodeClass.Object,
                out byte[] continuationPoint,
                out ReferenceDescriptionCollection references
            );

            return references;
        }

        /// <summary>
        /// 구독 생성
        /// </summary>
        public Subscription CreateSubscription(int publishingInterval = 1000)
        {
            if (_session == null || !_session.Connected)
            {
                throw new InvalidOperationException("서버에 연결되어 있지 않습니다.");
            }

            _subscription = new Subscription(_session.DefaultSubscription)
            {
                PublishingInterval = publishingInterval,
                PublishingEnabled = true,
                KeepAliveCount = 10,
                LifetimeCount = 100,
                MaxNotificationsPerPublish = 1000,
                Priority = 100
            };

            _session.AddSubscription(_subscription);
            _subscription.Create();

            Console.WriteLine($"구독이 생성되었습니다. ID: {_subscription.Id}");

            return _subscription;
        }

        /// <summary>
        /// 모니터링 항목 추가
        /// </summary>
        public MonitoredItem AddMonitoredItem(string nodeId, int samplingInterval = 1000)
        {
            if (_subscription == null)
            {
                throw new InvalidOperationException("먼저 구독을 생성해야 합니다.");
            }

            var monitoredItem = new MonitoredItem(_subscription.DefaultItem)
            {
                DisplayName = nodeId,
                StartNodeId = new NodeId(nodeId),
                AttributeId = Attributes.Value,
                SamplingInterval = samplingInterval,
                QueueSize = 10,
                DiscardOldest = true
            };

            monitoredItem.Notification += MonitoredItem_Notification;

            _subscription.AddItem(monitoredItem);
            _subscription.ApplyChanges();



            Console.WriteLine($"모니터링 항목 추가됨: {nodeId}");

            return monitoredItem;
        }

        /// <summary>
        /// 모니터링 알림 이벤트 핸들러
        /// </summary>
        private void MonitoredItem_Notification(MonitoredItem item, MonitoredItemNotificationEventArgs e)
        {
            var notification = e.NotificationValue as MonitoredItemNotification;
            if (notification != null)
            {
                string nodeId = item.DisplayName;
                var dataValue = notification.Value;

                string value = dataValue.Value?.ToString() ?? "null";
                string timestamp = dataValue.SourceTimestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff");

                // 파일에 저장할 문자열
                string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}," +
                              $" Tag={nodeId}," +
                              $" NodeId={item.StartNodeId}," +
                              $" Value={value}," +
                              $" Timestamp={timestamp}";

                // 한 줄 추가
                File.AppendAllText(LogFilePath, line + Environment.NewLine);

                // 기존 이벤트도 유지
                DataValueChanged?.Invoke(this, new DataValueChangedEventArgs
                {
                    NodeId = nodeId,
                    Value = dataValue,
                    Timestamp = dataValue.SourceTimestamp
                });

                // 콘솔 출력(선택)
                Console.WriteLine(line);
            }
        }

        /// <summary>
        /// 리소스 해제
        /// </summary>
        public void Dispose()
        {
            Disconnect();
        }
    }

    /// <summary>
    /// 데이터 값 변경 이벤트 인자
    /// </summary>
    public class DataValueChangedEventArgs : EventArgs
    {
        public string NodeId { get; set; }
        public DataValue Value { get; set; }
        public DateTime Timestamp { get; set; }
    }

    public class MySessionInstantiator : ISessionInstantiator
    {
        private IUserIdentity identity;

        public MySessionInstantiator(IUserIdentity userIdentity = null)
        {
            identity = userIdentity ?? new UserIdentity(new AnonymousIdentityToken());
        }

        // 1) ISessionChannel용
        public Session Create(
            ISessionChannel channel,
            ApplicationConfiguration configuration,
            ConfiguredEndpoint endpoint)
        {
            return new Session(channel, configuration, endpoint);
        }

        // 2) 인증서 포함 오버로드
        public Session Create(
            ITransportChannel channel,
            ApplicationConfiguration configuration,
            ConfiguredEndpoint endpoint,
            X509Certificate2 clientCertificate,
            EndpointDescriptionCollection availableEndpoints = null,
            StringCollection discoveryProfileUris = null)
        {
            return new Session(channel, configuration, endpoint, clientCertificate);
        }
    }
}
