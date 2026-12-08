using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Mails;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// Admin mail: send a letter (optionally with item attachments) to an online or offline
/// character.
/// </summary>
public class MailCmd : ICommand
{
    public string[] CommandNames { get; set; } = ["mail"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<receiver> <title> <body> [sender] [[itemId count] ...]";
    }

    public string GetCommandHelpText()
    {
        return "Sends an admin mail. Use '_' for a space inside the title or body. " +
               "Attachments are item template id / count pairs (max 10).";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (character == null)
            return;

        if (args.Length < 3)
        {
            CommandManager.SendDefaultHelpText(this, messageOutput);
            return;
        }

        var receiverName = args[0];
        var title = args[1].Replace('_', ' ');
        var body = args[2].Replace('_', ' ');
        var senderName = character.Name;
        var attachmentStart = 3;

        // Optional explicit sender name in the 4th slot when it is not a number pair.
        if (args.Length > 3 && !uint.TryParse(args[3], out _))
        {
            senderName = args[3];
            attachmentStart = 4;
        }

        var onlineReceiver = WorldManager.Instance.GetAllCharacters()
            .FirstOrDefault(c => string.Equals(c.Name, receiverName, StringComparison.OrdinalIgnoreCase));
        var receiverId = onlineReceiver?.Id ?? NameManager.Instance.GetCharacterId(receiverName);
        if (receiverId == 0)
        {
            CommandManager.SendErrorText(this, messageOutput, $"Character '{receiverName}' does not exist.");
            return;
        }

        var mail = new BaseMail
        {
            MailType = MailType.Admin,
            Title = title,
            ReceiverName = receiverName
        };
        mail.Header.SenderId = character.Id;
        mail.Header.SenderName = senderName;
        mail.Header.ReceiverId = receiverId;
        mail.Body.Text = body;
        mail.Body.SendDate = DateTime.UtcNow;
        mail.Body.RecvDate = DateTime.UtcNow;

        for (var index = attachmentStart; index + 1 < args.Length; index += 2)
        {
            if (!uint.TryParse(args[index], out var itemId) || !int.TryParse(args[index + 1], out var count))
            {
                CommandManager.SendErrorText(this, messageOutput,
                    $"Attachment parse error at '{args[index]} {args[index + 1]}' (expected itemId count).");
                return;
            }

            var template = ItemManager.Instance.GetTemplate(itemId);
            if (template == null)
            {
                CommandManager.SendErrorText(this, messageOutput, $"Item template {itemId} does not exist.");
                return;
            }

            if (mail.Body.Attachments.Count >= MailBody.MaxMailAttachments)
            {
                CommandManager.SendErrorText(this, messageOutput,
                    $"Too many attachments (max {MailBody.MaxMailAttachments}).");
                return;
            }

            count = Math.Clamp(count, 1, template.MaxCount);
            var grade = template.FixedGrade > 0 ? template.FixedGrade : 0;
            var item = ItemManager.Instance.Create(itemId, count, (byte)grade, true);
            item.OwnerId = receiverId;
            item.SlotType = SlotType.Mail;
            mail.Body.Attachments.Add(item);
        }

        if (!mail.Send())
        {
            CommandManager.SendErrorText(this, messageOutput, "Mail could not be sent.");
            return;
        }

        CommandManager.SendNormalText(this, messageOutput,
            $"Mail sent to {receiverName} ({receiverId}) with {mail.Body.Attachments.Count} attachment(s).");
    }
}
