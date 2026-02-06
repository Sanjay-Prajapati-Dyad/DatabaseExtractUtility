using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using System.Net.Http;
using Newtonsoft.Json.Linq;
using System.Net.Http.Headers;

namespace DatabaseExtractUtility
{
    public class clsSendEmail : IDisposable
    {
        private string _from = "", _bcc = "", _to = "", _cc = "", _bodyContent = "", _subject;
        List<string> m_attachments = new List<string>();
        Dictionary<string, byte[]> m_byteAttachment = new Dictionary<string, byte[]>();
        bool msgSendFlag = true;
        SmtpClient smtpClient = new SmtpClient();
        MailMessage message = new MailMessage();
        private bool disposed = false;

        public void addAttachment(string filename)
        {
            m_attachments.Add(filename);
        }
        public void addbyteAttachment(string Fname, byte[] fildata)
        {
            m_byteAttachment.Add(Fname, fildata);
        }
        public bool SendMail()
        {
            try
            {
                message.To.Clear();
                message.Attachments.Clear();
                SetFromAddress();
                message.From = new MailAddress(_from);
                message.Subject = _subject;
                message.IsBodyHtml = true;
                message.Body = _bodyContent;
                string[] _MultipleIDS = _to.Split(';');
                string strToReplace = "\\s[[\\s|a-z|A-Z|:|0-9]*[\\s]*[a-z|A-Z|:|0-9]*[\\s]*]";
                foreach (string toEmailid in _MultipleIDS)
                {
                    string toAdd = toEmailid;
                    toAdd = Regex.Replace(toEmailid, strToReplace, "");
                    message.To.Add(toAdd);
                }
                if (_cc != "")
                {
                    string[] _ccMultipleIDS = _cc.Split(';');
                    foreach (string toEmailid in _ccMultipleIDS)
                    {
                        string toAdd = toEmailid;
                        toAdd = Regex.Replace(toEmailid, strToReplace, "");
                        message.CC.Add(toAdd);
                    }
                }
                if (_bcc != "")
                {
                    string[] _bccMultipleIDS = _bcc.Split(';');

                    foreach (string toEmailid in _bccMultipleIDS)
                    {
                        string toAdd = toEmailid;
                        toAdd = Regex.Replace(toEmailid, strToReplace, "");
                        message.Bcc.Add(toAdd);
                    }
                }
                if (m_attachments.Count > 0)
                {
                    foreach (string strAttachment in m_attachments)
                        message.Attachments.Add(new System.Net.Mail.Attachment(strAttachment));
                }
                #region For byte Attachment
                if (m_byteAttachment.Count > 0)
                {
                    foreach (KeyValuePair<string, byte[]> Pair in m_byteAttachment)
                    {
                        byte[] bt = (byte[])Pair.Value; ;
                        MemoryStream m = new MemoryStream(bt);
                        message.Attachments.Add(new System.Net.Mail.Attachment(m, Pair.Key.ToString()));
                    }
                }
                #endregion 
                smtpClient.EnableSsl = false;
                smtpClient.Send(message);
            }
            catch (Exception ex)
            {
                msgSendFlag = false;
                throw ex;
            }
            return msgSendFlag;
        }

        private void SetFromAddress()
        {
            smtpClient.Host = "192.168.1.2";
            smtpClient.Port = 25;
            if (string.IsNullOrEmpty(_from))
                _from = "s.prajapati@dyadtech.com";
            smtpClient.EnableSsl = true;
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!disposed)
            {
                if (disposing)
                {
                    message?.Dispose();
                    smtpClient?.Dispose();
                }

                // Dispose unmanaged resources here if any

                disposed = true;
            }
        }

        ~clsSendEmail()
        {
            Dispose(false);
        }
        #region class property

        public string TO
        {
            get
            {
                return _to;
            }
            set
            {
                _to = value;
            }
        }

        public string CC
        {
            get
            {
                return _cc;
            }
            set
            {
                _cc = value;
            }
        }

        public string BCC
        {
            get
            {
                return _bcc;
            }
            set
            {
                _bcc = value;
            }
        }

        public string Subject
        {
            get
            {
                return _subject;
            }
            set
            {
                _subject = value;
            }
        }

        public string From
        {
            get
            {
                return _from;
            }
            set
            {
                _from = value;
            }
        }

        public string BodyContent
        {
            get
            {
                return _bodyContent;
            }
            set
            {
                _bodyContent = value;
            }
        }

        #endregion
    }

    public class clsSendEmail1
    {

        static string SEND_EMAIL_METHOD = "MS_GRAPH_OAUTH2_0_ROPC"; /* MS_GRAPH_OAUTH2_0_ROPC | MS_GRAPH_OAUTH2_0_CLIENT_CRENDETIALS */
        static string TENANT_ID = "78f5f9dd-f3fe-45ac-be8a-26e7a0c7e703";
        static string CLIENT_ID = "eb4eecc5-c207-4e69-9aa8-01bc219e5b6f";
        static string SENDER_USERNAME = "alis.mailbox@dyadtech.com";
        static string SENDER_PASSWORD = "<>Y@d~t3ch";
        static string CLIENT_SECRET = "";
        //static string CLIENT_SECRET = "X1_8Q~4~fA8av6kUlZz_ZWDg_HElWoAJfQN2scEh";

        private static string Token { get; set; }
        private static DateTime? TokenExpiry { get; set; }


        public bool SendMail()
        {
            bool IsSuccess = true;
            try
            {
                List<Recipient> t = new List<Recipient>();
                string[] _MultipleIDS = TO.Split(';');
                string strToReplace = "\\s[[\\s|a-z|A-Z|:|0-9]*[\\s]*[a-z|A-Z|:|0-9]*[\\s]*]";
                foreach (string toEmailid in _MultipleIDS)
                {
                    string toAdd = toEmailid;
                    toAdd = Regex.Replace(toEmailid, strToReplace, "");
                    t.Add(new Recipient()
                    {
                        emailAddress = new EmailAddress
                        {
                            address = toAdd
                        }
                    });
                }

                List<Recipient> c = new List<Recipient>();
                if (!string.IsNullOrEmpty(CC))
                {
                    string[] _MultipleIDScc = CC.Split(';');
                    string strToReplacecc = "\\s[[\\s|a-z|A-Z|:|0-9]*[\\s]*[a-z|A-Z|:|0-9]*[\\s]*]";
                    foreach (string ccEmailid in _MultipleIDScc)
                    {
                        string ccAdd = ccEmailid;
                        ccAdd = Regex.Replace(ccEmailid, strToReplacecc, "");
                        c.Add(new Recipient()
                        {
                            emailAddress = new EmailAddress
                            {
                                address = ccAdd
                            }
                        });
                    }
                }

                List<Attachment> att = new List<Attachment>();
                if (m_byteAttachment.Count > 0)
                {
                    foreach (KeyValuePair<string, byte[]> Pair in m_byteAttachment)
                    {
                        byte[] bt = (byte[])Pair.Value; ;
                        MemoryStream m = new MemoryStream(bt);
                        //message.Attachments.Add(new System.Net.Mail.Attachment(m, Pair.Key.ToString()));
                        att.Add(new Attachment()
                        {
                            contentBytes = Convert.ToBase64String(bt),
                            name = Pair.Key,
                            odatatype = "#microsoft.graph.fileAttachment",
                        });
                    }
                }

                MessageRoot messageRoot = new MessageRoot()
                {
                    message = new Message
                    {
                        subject = Subject,
                        body = new Body
                        {
                            contentType = "html",
                            content = BodyContent
                        },
                        toRecipients = t,
                        ccRecipients = c,
                        from = new From
                        {
                            emailAddress = new EmailAddress
                            {
                                address = SENDER_USERNAME
                            }
                        },
                        attachments = att
                    },
                    saveToSentItems = "true"
                };

                // string json = Newtonsoft.Json.JsonConvert.SerializeObject(messageRoot);

                sendEmail(messageRoot);
            }
            catch (Exception ex)
            {

            }
            return IsSuccess;
        }

        public static string GetToken()
        {

            try
            {
                if (string.IsNullOrEmpty(Token) || TokenExpiry == null || TokenExpiry.Value.AddSeconds(-5) < DateTime.Now)
                {
                    using (HttpClient httpClient = new HttpClient())
                    {
                        FormUrlEncodedContent formUrlEncodedContent = null;
                        if (SEND_EMAIL_METHOD == "MS_GRAPH_OAUTH2_0_ROPC")
                        {
                            formUrlEncodedContent = new FormUrlEncodedContent(new[]
                            {
                                new KeyValuePair<string,string>("client_id", CLIENT_ID),
                                new KeyValuePair<string,string>("scope", ".default"),
                                new KeyValuePair<string,string>("username", SENDER_USERNAME),
                                new KeyValuePair<string,string>("password", SENDER_PASSWORD),
                                new KeyValuePair<string,string>("grant_type", "password")
                            });
                        }
                        else if (SEND_EMAIL_METHOD == "MS_GRAPH_OAUTH2_0_CLIENT_CRENDETIALS")
                        {
                            formUrlEncodedContent = new FormUrlEncodedContent(new[]
                            {
                                new KeyValuePair<string,string>("client_id", CLIENT_ID),
                                new KeyValuePair<string,string>("scope", ".default"),
                                new KeyValuePair<string,string>("client_secret", CLIENT_SECRET),
                                new KeyValuePair<string,string>("grant_type", "client_credentials")
                            });
                        }

                        formUrlEncodedContent.Headers.ContentType = new MediaTypeWithQualityHeaderValue("application/x-www-form-urlencoded") { CharSet = "UTF-8" };
                        HttpResponseMessage httpResponseMessage = httpClient.PostAsync("https://login.microsoftonline.com/" + TENANT_ID + "/oauth2/v2.0/token", formUrlEncodedContent).Result;
                        string result = httpResponseMessage.Content.ReadAsStringAsync().Result;
                        if (httpResponseMessage.StatusCode != System.Net.HttpStatusCode.OK)
                            throw new Exception("Status Code = " + httpResponseMessage.StatusCode + Environment.NewLine + result);

                        dynamic jsonObject = JObject.Parse(result);
                        Token = jsonObject.access_token;
                        TokenExpiry = DateTime.Now.AddSeconds((int)jsonObject.expires_in);
                    }
                }

                return Token;
            }
            catch
            {
                throw;
            }
        }

        public static void sendEmail(MessageRoot messageRoot)
        {
            try
            {
                var client = new HttpClient();
                string Url = "";
                if (SEND_EMAIL_METHOD == "MS_GRAPH_OAUTH2_0_ROPC")
                    Url = "https://graph.microsoft.com/v1.0/me/sendMail";
                else if (SEND_EMAIL_METHOD == "MS_GRAPH_OAUTH2_0_CLIENT_CRENDETIALS")
                    Url = "https://graph.microsoft.com/v1.0/users/" + messageRoot.message.from.emailAddress.address + "/sendMail";
                var request = new HttpRequestMessage(HttpMethod.Post, Url);

                request.Headers.Add("Authorization", "Bearer " + GetToken());
                var content = new StringContent(Newtonsoft.Json.JsonConvert.SerializeObject(messageRoot), null, "application/json");
                request.Content = content;
                var response = client.SendAsync(request).Result;
                response.EnsureSuccessStatusCode();
                Console.WriteLine("Mail Sent");
            }
            catch
            {
                throw;
            }
        }

        public void addbyteAttachment(string Fname, byte[] fildata)
        {
            m_byteAttachment.Add(Fname, fildata);
        }

        public class Attachment
        {
            [JsonProperty("@odata.type")]
            public string odatatype { get; set; }
            public string name { get; set; }
            public string contentType { get; set; }
            public string contentBytes { get; set; }
        }

        public class Body
        {
            public string contentType { get; set; }
            public string content { get; set; }
        }

        public class EmailAddress
        {
            public string address { get; set; }
        }

        public class From
        {
            public EmailAddress emailAddress { get; set; }
        }

        public class Message
        {
            public string subject { get; set; }
            public Body body { get; set; }
            public List<Recipient> toRecipients { get; set; }
            public List<Recipient> ccRecipients { get; set; }
            public From from { get; set; }
            public string importance { get; set; }
            public List<Attachment> attachments { get; set; }
        }

        public class MessageRoot
        {
            public Message message { get; set; }
            public string saveToSentItems { get; set; }
        }

        public class Recipient
        {
            public EmailAddress emailAddress { get; set; }
        }

        //public class CcRecipient
        //{
        //    public EmailAddress emailAddress { get; set; }
        //}


        public string TO { get; set; }
        public string CC { get; set; }
        public string BCC { get; set; }
        public string Subject { get; set; }
        public string BodyContent { get; set; }
        Dictionary<string, byte[]> m_byteAttachment = new Dictionary<string, byte[]>();
    }
}
