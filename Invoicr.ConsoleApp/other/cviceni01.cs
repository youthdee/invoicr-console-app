namespace Invoicr.ConsoleApp.other;

public class cviceni01
{
    public cviceni01()
    {
    }

    private int maxCislo = 0;
    private static int[] knownPrimes = [2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37, 41, 43, 47, 53, 59, 61, 67, 71];

    public void Run()
    {
        while (true)
        {
            Console.WriteLine("Zadejte max číslo");
            string? input = Console.ReadLine();
            int.TryParse(input, out int parsed);

            if (parsed != 0)
            {
                maxCislo = parsed;
                break;
            }
        }

        int start = 1;
        List<int> primes = new();

        while (start <= maxCislo)
        {
            for (int i = 0; i < knownPrimes.Length - 1; i++)
            {
                if (start % knownPrimes[i] == 0)
                {
                    //násobek prvočísla, není prvočíslo
                    primes[i] = 0; //identifikátor 
                }
            }

            start++;
        }


        foreach (var prime in primes)
        {
            Console.WriteLine($"{prime}");
        }
    }
}